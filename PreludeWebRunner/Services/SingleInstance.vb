' =====================================================================
'  SingleInstance.vb
'  ---------------------------------------------------------------------
'  Keeps to one Prelude window per copy of Prelude. Starting it again
'  (e.g. from the Start menu while it's already sitting in the tray)
'  brings the existing window to the front instead of opening a second
'  one - two copies would fight over the same port and models.
'
'  How:
'    * A named Mutex marks "Prelude from this folder is running".
'    * A named event lets a second copy signal the first to show itself;
'      the second copy then exits straight away.
'  The names include a code made from Prelude's folder, so separate
'  copies in different folders (e.g. a Debug and a Release build) don't
'  block each other. "Local\" = this Windows sign-in session only.
' =====================================================================

Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading

Public NotInheritable Class SingleInstance

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>Start of both object names.</summary>
    Private Const NamePrefix As String = "Local\PreludeLocalModelRunner."

    ''' <summary>How many hex characters of the folder hash go into the names (plenty to avoid clashes).</summary>
    Private Const FolderCodeLength As Integer = 16

    ''' <summary>Held for as long as this copy runs. Never disposed early (that would release it).</summary>
    Private Shared instanceMutex As Mutex
    Private Shared ownsInstanceMutex As Boolean

    ''' <summary>The "please show yourself" signal shared by all copies from this folder.</summary>
    Private Shared activationSignal As EventWaitHandle
    Private Shared activationWaitRegistration As RegisteredWaitHandle

    ''' <summary>
    ''' Returns True if this is the only copy running (it becomes the owner). Returns False if another
    ''' copy from the same folder is already running.
    ''' </summary>
    Public Shared Function TryClaim() As Boolean
        Dim createdNew As Boolean
        Dim candidateMutex As New Mutex(True, NamePrefix & "Instance." & GetFolderCode(), createdNew)
        If Not createdNew Then
            candidateMutex.Dispose()
            Return False
        End If
        instanceMutex = candidateMutex
        ownsInstanceMutex = True
        Return True
    End Function

    ''' <summary>Called by a second copy: asks the running copy to show its window.</summary>
    Public Shared Sub SignalRunningInstance()
        Try
            Using signal = EventWaitHandle.OpenExisting(NamePrefix & "Activate." & GetFolderCode())
                signal.Set()
            End Using
        Catch ex As WaitHandleCannotBeOpenedException
            ' The first copy is still starting up and hasn't created the signal yet - nothing to do.
        End Try
    End Sub

    ''' <summary>
    ''' Called by the running copy: runs onActivationRequested (on a background thread) each time a
    ''' second copy asks it to show itself.
    ''' </summary>
    Public Shared Sub ListenForActivation(onActivationRequested As Action)
        activationSignal = New EventWaitHandle(False, EventResetMode.AutoReset, NamePrefix & "Activate." & GetFolderCode())
        ' A thread-pool wait costs nothing while idle. "False" = keep listening after each signal.
        activationWaitRegistration = ThreadPool.RegisterWaitForSingleObject(
            activationSignal,
            Sub(state As Object, timedOut As Boolean) onActivationRequested(),
            Nothing, Timeout.Infinite, False)
    End Sub

    ''' <summary>Unregisters the activation listener and releases the single-instance handles on exit.</summary>
    Public Shared Sub Release()
        If activationWaitRegistration IsNot Nothing Then
            activationWaitRegistration.Unregister(Nothing)
            activationWaitRegistration = Nothing
        End If
        If activationSignal IsNot Nothing Then
            activationSignal.Dispose()
            activationSignal = Nothing
        End If
        If instanceMutex IsNot Nothing Then
            If ownsInstanceMutex Then
                Try
                    instanceMutex.ReleaseMutex()
                Catch ex As ApplicationException
                    ' Called from a different thread during shutdown - disposing closes the OS handle anyway.
                End Try
                ownsInstanceMutex = False
            End If
            instanceMutex.Dispose()
            instanceMutex = Nothing
        End If
    End Sub

    ''' <summary>Short code made from Prelude's folder path (case-insensitive), used in the object names.</summary>
    Private Shared Function GetFolderCode() As String
        Dim folder = AppPaths.ApplicationFolder.TrimEnd("\"c).ToUpperInvariant()
        Using hasher = SHA256.Create()
            Dim hash = hasher.ComputeHash(Encoding.UTF8.GetBytes(folder))
            Return BitConverter.ToString(hash).Replace("-", String.Empty).Substring(0, FolderCodeLength)
        End Using
    End Function

End Class
