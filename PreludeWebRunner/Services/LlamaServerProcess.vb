' =====================================================================
'  LlamaServerProcess.vb
'  ---------------------------------------------------------------------
'  Starts llama-server.exe hidden (no console window), passes its output
'  on line by line for the Server Log, tells us when the model has
'  finished loading (by polling the /health address), and stops it.
'
'  Making sure the model always unloads:
'    * Each started llama-server is put into ChildProcessJob, so Windows
'      ends it automatically if Prelude ends in any way (even a crash or
'      "End task").
'    * Every running server is also tracked here, so StopAll can end them
'      from Prelude's exit / crash handlers as a second safety net.
'
'  Events are raised on background threads - the window must hand them
'  over to the UI thread (Dispatcher) before touching any controls.
' =====================================================================

Imports System.Net
Imports System.Net.Http
Imports System.Text
Imports System.Threading

Public Class LlamaServerProcess
    Implements IDisposable

    ''' <summary>How long to wait between "is it ready yet?" checks while the model loads.</summary>
    Private Const HealthPollIntervalMilliseconds As Integer = 500
    ''' <summary>Give up on a single health check after this long (the next one is tried anyway).</summary>
    Private Const HealthRequestTimeoutSeconds As Integer = 3
    ''' <summary>How long to wait for the process to end after asking it to stop.</summary>
    Private Const StopWaitMilliseconds As Integer = 5000

    ''' <summary>Separate web client for health checks, with a short timeout.</summary>
    Private Shared ReadOnly healthClient As New HttpClient() With {
        .Timeout = TimeSpan.FromSeconds(HealthRequestTimeoutSeconds)
    }

    ''' <summary>The /slots address reports whether the model is busy generating (used for "unload when idle").</summary>
    Private Const SlotsPath As String = "/slots"

    ''' <summary>Text in the /slots reply that means a slot is working on a request.</summary>
    Private Shared ReadOnly BusySlotPattern As New Text.RegularExpressions.Regex("""is_processing""\s*:\s*true")

    ''' <summary>Every llama-server Prelude has started and not yet disposed (for StopAll).</summary>
    Private Shared ReadOnly runningServers As New HashSet(Of LlamaServerProcess)()
    Private Shared ReadOnly runningServersLock As New Object()

    Private ReadOnly processLock As New Object()
    Private serverProcess As Process

    ''' <summary>True if Windows will end this llama-server automatically when Prelude ends (see ChildProcessJob).</summary>
    Public ReadOnly Property IsGuardedByJob As Boolean
        Get
            Return guardedByJob
        End Get
    End Property
    Private guardedByJob As Boolean

    ''' <summary>A line printed by llama-server (normal or error output).</summary>
    Public Event OutputReceived(line As String)

    ''' <summary>llama-server ended (for any reason, including Stop()).</summary>
    Public Event Exited(exitCode As Integer)

    ''' <summary>True while the process is running.</summary>
    Public ReadOnly Property IsRunning As Boolean
        Get
            Dim proc As Process
            SyncLock processLock
                proc = serverProcess
            End SyncLock
            If proc Is Nothing Then Return False
            Try
                Return Not proc.HasExited
            Catch ex As Exception When IsProcessLifecycleException(ex)
                Return False
            End Try
        End Get
    End Property

    ''' <summary>
    ''' How much memory llama-server is using right now (its working set, in bytes), or 0 if it isn't
    ''' running. Used to estimate the loading percentage: while loading, this grows towards the size of
    ''' the model file as the model is read in.
    ''' </summary>
    Public ReadOnly Property MemoryInUseBytes As Long
        Get
            Dim proc As Process
            SyncLock processLock
                proc = serverProcess
            End SyncLock
            If proc Is Nothing Then Return 0
            Try
                If proc.HasExited Then Return 0
                proc.Refresh()
                Return proc.WorkingSet64
            Catch ex As Exception When IsProcessLifecycleException(ex)
                ' It ended or was disposed between the check and the read.
                Return 0
            End Try
        End Get
    End Property

    ''' <summary>Starts llama-server with the planned arguments. Throws if it can't be started.</summary>
    Public Sub Start(serverExePath As String, plan As ServerLaunchPlan)
        Dim startInfo As New ProcessStartInfo(serverExePath, plan.CommandLine) With {
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .StandardOutputEncoding = Encoding.UTF8,
            .StandardErrorEncoding = Encoding.UTF8,
            .WorkingDirectory = IO.Path.GetDirectoryName(serverExePath)
        }

        Dim newProcess As New Process() With {.StartInfo = startInfo, .EnableRaisingEvents = True}
        AddHandler newProcess.OutputDataReceived, AddressOf OnProcessOutput
        AddHandler newProcess.ErrorDataReceived, AddressOf OnProcessOutput
        AddHandler newProcess.Exited, AddressOf OnProcessExited

        Try
            newProcess.Start()
        Catch
            UnhookProcessHandlers(newProcess)
            newProcess.Dispose()
            Throw
        End Try

        SyncLock processLock
            serverProcess = newProcess
        End SyncLock

        ' Straight away, before it can start any helper processes: tie its life to Prelude's.
        guardedByJob = ChildProcessJob.TryAddProcess(newProcess)
        SyncLock runningServersLock
            runningServers.Add(Me)
        End SyncLock

        newProcess.BeginOutputReadLine()
        newProcess.BeginErrorReadLine()
    End Sub

    ''' <summary>Sets how much CPU time Windows gives llama-server compared with other programs.</summary>
    Public Sub SetPriority(priority As ProcessPriorityClass)
        Dim proc As Process
        SyncLock processLock
            proc = serverProcess
        End SyncLock
        If proc Is Nothing Then Return
        Try
            If Not proc.HasExited Then proc.PriorityClass = priority
        Catch ex As Exception When IsProcessLifecycleException(ex)
            ' It ended in the meantime, or Windows refused (e.g. a policy) - the priority just stays as it was.
            Debug.WriteLine("Could not set llama-server priority: " & ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Asks the server whether it is busy generating a reply right now (for "unload when idle").
    ''' Returns False if it can't tell (e.g. this llama.cpp has no /slots address).
    ''' apiKey = the Broadcast password if one is in use, otherwise "".
    ''' </summary>
    Public Shared Async Function IsGeneratingAsync(serverBaseUrl As String, apiKey As String) As Task(Of Boolean)
        Try
            Using request As New HttpRequestMessage(HttpMethod.Get, serverBaseUrl & SlotsPath)
                If Not String.IsNullOrEmpty(apiKey) Then
                    request.Headers.Authorization = New Headers.AuthenticationHeaderValue("Bearer", apiKey)
                End If
                Using response = Await healthClient.SendAsync(request)
                    If response.StatusCode <> HttpStatusCode.OK Then Return False
                    Dim slotsJson = Await response.Content.ReadAsStringAsync()
                    Return BusySlotPattern.IsMatch(slotsJson)
                End Using
            End Using
        Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse
                                   TypeOf ex Is TaskCanceledException OrElse
                                   TypeOf ex Is UriFormatException OrElse
                                   TypeOf ex Is InvalidOperationException
            Return False
        End Try
    End Function

    ''' <summary>
    ''' Ends every llama-server Prelude started. Last-resort safety net, called when Prelude is exiting
    ''' or has hit an unexpected error. Safe to call from any thread and more than once.
    ''' </summary>
    Public Shared Sub StopAll()
        Dim serversToStop As LlamaServerProcess()
        SyncLock runningServersLock
            serversToStop = runningServers.ToArray()
        End SyncLock
        For Each server In serversToStop
            server.Stop()
        Next
    End Sub

    ''' <summary>
    ''' Waits until /health answers "OK" (model loaded) - returns True - or the process ends - returns False.
    ''' Large models on CPU can take minutes, so there is no time limit; cancel to give up.
    ''' </summary>
    Public Async Function WaitUntilReadyAsync(healthUrl As String, cancellation As CancellationToken) As Task(Of Boolean)
        Dim parsedHealthUri As Uri = Nothing
        If Not Uri.TryCreate(healthUrl, UriKind.Absolute, parsedHealthUri) Then Return False

        While IsRunning
            cancellation.ThrowIfCancellationRequested()
            Try
                Using response = Await healthClient.GetAsync(parsedHealthUri, cancellation)
                    ' 200 = ready. (503 means "still loading".)
                    If response.StatusCode = HttpStatusCode.OK Then Return True
                End Using
            Catch ex As HttpRequestException
                ' Not listening yet - keep waiting.
            Catch ex As TaskCanceledException When Not cancellation.IsCancellationRequested
                ' That single request timed out - keep waiting.
            End Try
            Await Task.Delay(HealthPollIntervalMilliseconds, cancellation)
        End While
        Return False
    End Function

    ''' <summary>Stops llama-server (safe to call when it isn't running).</summary>
    Public Sub [Stop]()
        Dim proc As Process
        SyncLock processLock
            proc = serverProcess
        End SyncLock
        StopProcessInstance(proc)
    End Sub

    Private Shared Sub StopProcessInstance(proc As Process)
        If proc Is Nothing Then Return
        Try
            If Not proc.HasExited Then
                proc.Kill()
                proc.WaitForExit(StopWaitMilliseconds)
            End If
        Catch ex As Exception When IsProcessLifecycleException(ex)
            Debug.WriteLine("Could not stop llama-server: " & ex.Message)
        End Try
    End Sub

    Private Sub UnhookProcessHandlers(proc As Process)
        If proc Is Nothing Then Return
        RemoveHandler proc.OutputDataReceived, AddressOf OnProcessOutput
        RemoveHandler proc.ErrorDataReceived, AddressOf OnProcessOutput
        RemoveHandler proc.Exited, AddressOf OnProcessExited
    End Sub

    Private Sub OnProcessOutput(sender As Object, e As DataReceivedEventArgs)
        ' Data is Nothing once the stream closes.
        If e.Data IsNot Nothing Then RaiseEvent OutputReceived(e.Data)
    End Sub

    Private Sub OnProcessExited(sender As Object, e As EventArgs)
        Dim exitCode = 0
        Dim proc = TryCast(sender, Process)
        If proc IsNot Nothing Then
            Try
                exitCode = proc.ExitCode
            Catch ex As Exception When IsProcessLifecycleException(ex)
                ' Exit code not available (already disposed) - report 0.
            End Try
        End If
        RaiseEvent Exited(exitCode)
    End Sub

    Private Shared Function IsProcessLifecycleException(ex As Exception) As Boolean
        Return TypeOf ex Is InvalidOperationException OrElse
               TypeOf ex Is ObjectDisposedException OrElse
               TypeOf ex Is ComponentModel.Win32Exception
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        Dim proc As Process
        SyncLock processLock
            proc = serverProcess
            serverProcess = Nothing
        End SyncLock

        SyncLock runningServersLock
            runningServers.Remove(Me)
        End SyncLock

        If proc IsNot Nothing Then
            UnhookProcessHandlers(proc)
            StopProcessInstance(proc)
            proc.Dispose()
        End If
    End Sub

End Class
