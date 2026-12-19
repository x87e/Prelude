' =====================================================================
'  Application.xaml.vb
'  ---------------------------------------------------------------------
'  Decides how the program starts:
'
'    PreludeWebRunner.exe                    -> normal app: show MainWindow
'    PreludeWebRunner.exe --startup          -> same, started by Windows at sign-in
'                                               ("Start with Windows"); "Start
'                                               minimised" applies
'    PreludeWebRunner.exe --mcp-web-server   -> no window: act as the web
'                                               tool server llama-server
'                                               launches when Web Access is on
'
'  Normal mode also:
'    * allows only one Prelude window per folder - starting it again just
'      brings the running one to the front (see SingleInstance);
'    * makes sure the model is unloaded however Prelude ends: Windows
'      shutting down / signing out, or an unexpected error;
'    * if an unexpected error does close Prelude, writes the full details
'      to logs\crash.log and says so in a message before it closes.
' =====================================================================

Imports System.Globalization
Imports System.IO
Imports System.Threading
Imports System.Windows.Threading

Class Application

    ''' <summary>The main window (Nothing in tool-server mode).</summary>
    Private preludeWindow As Global.PreludeWebRunner.MainWindow

    ''' <summary>Date and time format at the top of each entry in crash.log.</summary>
    Private Const CrashTimeFormat As String = "yyyy-MM-dd HH:mm:ss"

    ''' <summary>
    ''' 1 once an error has been logged and shown (set atomically). An error on the UI thread may hit both
    ''' handlers below, so this stops it being logged twice (or a second message appearing).
    ''' </summary>
    Private Shared crashReportedFlag As Integer

    Protected Overrides Sub OnStartup(e As StartupEventArgs)
        MyBase.OnStartup(e)

        If HasSwitch(e, McpWebServer.CommandLineSwitch) Then
            ' Tool-server mode: serve requests until llama-server closes the connection, then exit.
            ' There is no window, so a crash must never show an error dialog nobody can see:
            ' report it on the error output (llama-server logs it) and exit with a failure code.
            Const FailureExitCode As Integer = 1
            Dim exitCode As Integer
            Try
                exitCode = McpWebServer.Run()
            Catch ex As Exception
                Console.Error.WriteLine("Prelude web tool server failed: " & ex.Message)
                exitCode = FailureExitCode
            End Try
            Shutdown(exitCode)
            Return
        End If

        ' Already running from this folder? Bring that window to the front and stop here.
        If Not SingleInstance.TryClaim() Then
            SingleInstance.SignalRunningInstance()
            Shutdown()
            Return
        End If

        ' Safety nets: whatever happens, never leave a model loaded after Prelude has gone.
        AddHandler AppDomain.CurrentDomain.UnhandledException, AddressOf OnUnhandledException
        AddHandler AppDomain.CurrentDomain.ProcessExit, Sub(sender As Object, args As EventArgs) EmergencyCleanUp()
        AddHandler DispatcherUnhandledException, AddressOf OnDispatcherUnhandledException

        ' Normal mode: show the main window. The app closes when it does.
        ' (Fully qualified: inside Application, "MainWindow" alone would mean the Application.MainWindow property.)
        preludeWindow = New Global.PreludeWebRunner.MainWindow() With {
            .StartedByWindows = HasSwitch(e, StartupRegistration.StartedByWindowsSwitch)
        }
        Me.MainWindow = preludeWindow

        ' "Start minimised" (only when Windows started Prelude). With the tray option on, the window
        ' then hides itself into the tray as soon as it has loaded.
        If preludeWindow.StartedByWindows AndAlso preludeWindow.StartsMinimised Then
            preludeWindow.WindowState = WindowState.Minimized
            preludeWindow.ShowActivated = False
        End If
        preludeWindow.Show()

        ' A second copy of Prelude asks this one to show itself (the request arrives on a background thread).
        Dim windowToActivate = preludeWindow
        SingleInstance.ListenForActivation(Sub() windowToActivate.Dispatcher.InvokeAsync(Sub() windowToActivate.BringToFront()))
    End Sub

    ''' <summary>Windows is shutting down or the user is signing out: unload the model straight away.</summary>
    Protected Overrides Sub OnSessionEnding(e As SessionEndingCancelEventArgs)
        If preludeWindow IsNot Nothing Then preludeWindow.HandleSessionEnding()
        MyBase.OnSessionEnding(e)
    End Sub

    ''' <summary>Last-chance clean-up whenever the app exits normally.</summary>
    Protected Overrides Sub OnExit(e As ExitEventArgs)
        EmergencyCleanUp()
        SingleInstance.Release()
        MyBase.OnExit(e)
    End Sub

    ''' <summary>
    ''' An error nothing else caught, on the UI thread: unload the model, record the error in crash.log
    ''' and tell the user, before closing Prelude cleanly.
    ''' </summary>
    Private Sub OnDispatcherUnhandledException(sender As Object, e As DispatcherUnhandledExceptionEventArgs)
        EmergencyCleanUp()
        If preludeWindow IsNot Nothing Then preludeWindow.HideTrayIconOnCrash()
        ReportCrash(e.Exception, showMessage:=True)
        e.Handled = True
        Shutdown(1)
    End Sub

    ''' <summary>
    ''' An error nothing else caught, on any thread: unload the model and record the error before the
    ''' process ends. (No message here: this may not be the UI thread.)
    ''' </summary>
    Private Sub OnUnhandledException(sender As Object, e As UnhandledExceptionEventArgs)
        EmergencyCleanUp()
        ReportCrash(TryCast(e.ExceptionObject, Exception), showMessage:=False)
    End Sub

    ''' <summary>Stops every llama-server and deletes any temporary plain-text Broadcast password file.</summary>
    Private Shared Sub EmergencyCleanUp()
        LlamaServerProcess.StopAll()
        Try
            If File.Exists(AppPaths.ApiKeyFile) Then File.Delete(AppPaths.ApiKeyFile)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try
    End Sub

    ''' <summary>
    ''' Appends the error's full details to logs\crash.log and, if asked, shows a plain Windows message
    ''' saying what happened and where the details are. Only the first error is reported.
    ''' </summary>
    Private Shared Sub ReportCrash(crashError As Exception, showMessage As Boolean)
        If crashError Is Nothing OrElse Interlocked.CompareExchange(crashReportedFlag, 1, 0) <> 0 Then Return

        Dim savedToLog = WriteCrashLog(crashError)

        If Not showMessage Then Return
        Dim message = "Something went wrong and Prelude has to close." & Environment.NewLine &
                      Environment.NewLine &
                      crashError.GetType().Name & ": " & crashError.Message & Environment.NewLine &
                      Environment.NewLine &
                      If(savedToLog,
                         "The full details were saved to:" & Environment.NewLine & AppPaths.CrashLogFile,
                         "The details couldn't be saved to " & AppPaths.CrashLogFile & ".")
        ' A plain Windows message box, not Prelude's own dialog: Prelude's window may be what broke.
        System.Windows.MessageBox.Show(message, "Prelude has to close", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error)
    End Sub

    ''' <summary>
    ''' Adds one entry to crash.log: when, which Prelude and Windows version, and the full error with
    ''' its stack trace. Returns False if the file couldn't be written.
    ''' </summary>
    Private Shared Function WriteCrashLog(crashError As Exception) As Boolean
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(AppPaths.CrashLogFile))
            Dim entry = "===== " & DateTime.Now.ToString(CrashTimeFormat, CultureInfo.InvariantCulture) & " =====" & Environment.NewLine &
                        "Prelude " & GetType(Application).Assembly.GetName().Version.ToString() & " on " & Environment.OSVersion.VersionString & Environment.NewLine &
                        crashError.ToString() & Environment.NewLine & Environment.NewLine
            File.AppendAllText(AppPaths.CrashLogFile, entry)
            Return True
        Catch ex As Exception
            ' Deliberately catches everything: Prelude is already closing because of an error, and
            ' failing to write the log must not cause a second one. The message says it wasn't saved.
            Return False
        End Try
    End Function

    ''' <summary>True if the command line contains the given switch (any letter case).</summary>
    Private Shared Function HasSwitch(e As StartupEventArgs, switchText As String) As Boolean
        Return e.Args.Any(Function(argument) String.Equals(argument, switchText, StringComparison.OrdinalIgnoreCase))
    End Function

End Class
