' =====================================================================
'  MainWindow.Server.vb   (part of the MainWindow class)
'  ---------------------------------------------------------------------
'  Run / Stop, the model-chat button, the Server Log (now a section of the
'  Application page) and the "while a model runs" options: priority,
'  keeping the PC awake, unloading when idle, opening chat when loaded.
'
'  The model always unloads when Prelude ends: llama-server is tied to
'  Prelude with ChildProcessJob (see LlamaServerProcess), and closing /
'  exiting is handled in MainWindow.Tray.vb.
'
'  States:   Stopped --Run--> Loading --(/health OK)--> Running
'                ^                 |                       |
'                +-----Stop--------+--------Stop-----------+
'  If llama-server ends on its own (e.g. the model failed to load), the
'  app goes back to Stopped and offers to show the log.
'
'  The chat button (left of Run) is only enabled while Running, and opens
'  llama-server's built-in chat page at http://host:port/.
' =====================================================================

Imports System.IO
Imports System.Threading
Imports System.Windows.Shell
Imports System.Windows.Threading

Partial Class MainWindow

#Region "Server state"

    ''' <summary>The three states of the Run button.</summary>
    Private Enum ServerState
        Stopped
        Loading
        Running
    End Enum

    Private currentServerState As ServerState = ServerState.Stopped

    ''' <summary>The running llama-server (Nothing when stopped).</summary>
    Private serverProcess As LlamaServerProcess

    ''' <summary>Cancels the "wait until loaded" loop (and pre-start checks) when Stop is pressed.</summary>
    Private serverStartCancellation As CancellationTokenSource

    ''' <summary>Incremented on every start or stop so an interrupted start-up attempt never carries on after Stop.</summary>
    Private serverLaunchId As Integer

    ''' <summary>True when we stopped the server ourselves (so its exit isn't reported as a failure).</summary>
    Private isStoppingServerOnPurpose As Boolean

    ''' <summary>Address of the running server's chat page.</summary>
    Private runningServerUrl As String = String.Empty

    ''' <summary>Broadcast password the running server was started with (used when polling /slots).</summary>
    Private runningServerApiKey As String = String.Empty

    ''' <summary>Run-button text for each state.</summary>
    Private Const RunCaption As String = "Run"
    Private Const LoadingCaption As String = "Loading..."
    Private Const StopCaption As String = "Stop"

    ''' <summary>Hosts meaning "listen on every network card" - the browser must use 127.0.0.1 instead.</summary>
    Private Shared ReadOnly ListenOnAllAddresses As String() = {"0.0.0.0", "::", "::0", "0:0:0:0:0:0:0:0", ""}
    Private Const LocalBrowseHost As String = "127.0.0.1"
    Private Const HealthPath As String = "/health"

    ''' <summary>The log box is trimmed to the newest part once it gets this long (keeps the app responsive).</summary>
    Private Const MaxLogCharacters As Integer = 300000

    ''' <summary>How often "unload when idle" checks whether the model is still being used.</summary>
    Private Shared ReadOnly IdleCheckInterval As TimeSpan = TimeSpan.FromSeconds(30)

    ''' <summary>Last time llama-server printed anything (UTC ticks, accessed atomically across threads). Used for "unload when idle".</summary>
    Private lastServerActivityTicks As Long = DateTime.UtcNow.Ticks

    ''' <summary>Runs the idle check while a model is loaded (Nothing when not needed).</summary>
    Private idleCheckTimer As DispatcherTimer

    ''' <summary>True while an idle check is waiting for the server's answer (so checks never overlap).</summary>
    Private isIdleCheckRunning As Boolean

    ''' <summary>Copy of the Server Log on disk (only while "Save the server log to a file" is on).</summary>
    Private serverLogFile As ServerLogFile

    ''' <summary>Approximate character count in server_log_text (avoids copying the whole log string on every line).</summary>
    Private serverLogCharCount As Integer

    ' ----- Loading percentage (title bar, taskbar button and tray tooltip) -----
    ' llama-server doesn't report how far through loading it is, so Prelude estimates it: while loading,
    ' the memory llama-server uses grows towards the size of the model file as the model is read in.
    ' Checked LoadProgressInterval times a second while loading. Loading itself runs in llama-server's
    ' own process, so Prelude's window stays responsive and a simple timer keeps the figure current.

    ''' <summary>How often the loading percentage is updated.</summary>
    Private Shared ReadOnly LoadProgressInterval As TimeSpan = TimeSpan.FromMilliseconds(250)

    ''' <summary>The estimate is held below 100% until llama-server actually says it is ready.</summary>
    Private Const MaximumEstimatedLoadPercent As Integer = 99

    ''' <summary>Updates the loading percentage while a model loads (Nothing otherwise).</summary>
    Private loadProgressTimer As DispatcherTimer

    ''' <summary>Size of the model being loaded, in bytes (all parts of a split model).</summary>
    Private loadingModelSizeBytes As Long

    ''' <summary>Name of the model being loaded, for the title bar text.</summary>
    Private loadingModelName As String = String.Empty

    ''' <summary>Highest percentage shown so far (it never goes backwards, even if memory use dips).</summary>
    Private loadPercentShown As Integer

    ''' <summary>True while a model is loading or running.</summary>
    Private ReadOnly Property IsServerActive As Boolean
        Get
            Return currentServerState <> ServerState.Stopped
        End Get
    End Property

#End Region

#Region "Run / Stop"

    ''' <summary>Run starts the model; while loading or running the same button stops it.</summary>
    Private Async Sub OnRunModelClick(sender As Object, e As RoutedEventArgs) Handles run_model.Click
        If IsServerActive Then
            StopServer()
        Else
            Await StartServerAsync()
        End If
    End Sub

    ''' <summary>Checks everything is ready, builds the command line, starts llama-server and waits for it to load.</summary>
    Private Async Function StartServerAsync() As Task
        If IsServerActive Then Return
        CommitPendingSettingEdits()

        Dim model = TryCast(model_selector.SelectedItem, ModelEntry)
        If model Is Nothing OrElse model.IsPlaceholder Then
            MessageDialog.ShowMessage(Me, "No model selected",
                                      "Choose a model in the dropdown. Models are found in the folder set under Advanced Settings > llama.cpp & Folders.")
            Return
        End If

        Dim serverExePath = currentAppSettings.GetLlamaServerPath()
        If Not IO.File.Exists(serverExePath) Then
            ShowLlamaSetupDialog()
            Return
        End If

        ' Never start an unprotected network server when a password is required but not set.
        If IsBroadcastPasswordMissing() Then
            MessageDialog.ShowMessage(Me, "Broadcast password needed",
                "Broadcast is on with 'Require password', but no password of at least 4 characters is set. Set one on the " &
                "Broadcast page (or turn off 'Require password' to share without one).")
            ShowAdvancedSection(nav_broadcast)
            Return
        End If

        Dim launchHost = If(currentAppSettings.GetEffectiveServerHost(), String.Empty).Trim()
        Dim launchPort = currentAppSettings.ServerPort
        Dim targetServerUrl = TryBuildServerUrl(launchHost, launchPort)
        If targetServerUrl Is Nothing Then
            MessageDialog.ShowMessage(Me, "Invalid server address",
                "'" & launchHost & "' with port " & launchPort & " isn't a valid server address. Check Address and Port under llama.cpp & Folders.")
            ShowAdvancedSection(nav_engine)
            Return
        End If

        Dim launchWebAccess = currentAppSettings.WebAccessEnabled
        Dim launchApiKey = currentAppSettings.GetEffectiveBroadcastPassword()

        ' Used for the loading percentage (see UpdateLoadProgress).
        loadingModelSizeBytes = model.SizeBytes
        loadingModelName = model.DisplayName

        serverLaunchId += 1
        Dim thisLaunchId = serverLaunchId
        ResetStartCancellation()
        Dim launchCancellation As New CancellationTokenSource()
        serverStartCancellation = launchCancellation

        SetServerState(ServerState.Loading)

        ' Work out which options this llama.cpp version understands, then build the command line.
        Dim plan As ServerLaunchPlan
        Try
            Dim capabilities = Await Task.Run(Function() ServerCapabilities.Detect(serverExePath), launchCancellation.Token)
            If thisLaunchId <> serverLaunchId OrElse launchCancellation.IsCancellationRequested OrElse currentServerState <> ServerState.Loading Then
                Return
            End If
            plan = ServerArgumentsBuilder.Build(currentLaunchSettings, model, launchHost,
                                                launchPort, capabilities, AppPaths.WebUiConfigFile,
                                                launchWebAccess, launchApiKey)
        Catch ex As OperationCanceledException
            Return
        Catch ex As Exception
            If thisLaunchId = serverLaunchId Then
                ResetStartCancellation()
                SetServerState(ServerState.Stopped)
                DeleteApiKeyFile()
                MessageDialog.ShowMessage(Me, "Couldn't prepare the model", ex.Message)
            End If
            Return
        End Try

        ' Safety: a password was asked for but this llama.cpp can't enforce one - don't start it open to the network.
        If plan.PasswordUnsupported Then
            ResetStartCancellation()
            SetServerState(ServerState.Stopped)
            DeleteApiKeyFile()
            MessageDialog.ShowMessage(Me, "Password not supported",
                "This llama.cpp version has no API-key option, so it can't require a password. The model was not started. " &
                "Update llama.cpp (llama.cpp & Folders > Check for updates), or share without a password.")
            Return
        End If

        currentAppSettings.RememberRecentModel(model.FullPath)
        SaveAppSettings()

        AppendServerLog(String.Empty)
        AppendServerLog("> " & ServerArgumentsBuilder.QuoteArgument(serverExePath) & " " & plan.MaskedCommandLine)
        For Each skipped In plan.SkippedSettings
            AppendServerLog("[Prelude] Not supported by this llama.cpp version, so left out: " & skipped)
        Next
        ReportWebAccessStatus(plan)
        ' Stop might have been triggered (e.g. from the tray) while a warning dialog was open.
        If thisLaunchId <> serverLaunchId OrElse launchCancellation.IsCancellationRequested OrElse currentServerState <> ServerState.Loading Then
            DeleteApiKeyFile()
            Return
        End If
        ReportBroadcastStatus()

        ' Start the process.
        Dim launchedProcess As New LlamaServerProcess()
        serverProcess = launchedProcess
        AddHandler launchedProcess.OutputReceived, AddressOf OnServerOutputReceived
        AddHandler launchedProcess.Exited, AddressOf OnServerExited
        isStoppingServerOnPurpose = False
        Try
            launchedProcess.Start(serverExePath, plan)
        Catch ex As Exception
            AppendServerLog("[Prelude] Could not start llama-server: " & ex.Message)
            ReleaseServerProcess()
            ResetStartCancellation()
            SetServerState(ServerState.Stopped)
            DeleteApiKeyFile()
            MessageDialog.ShowMessage(Me, "Couldn't start llama-server", ex.Message)
            Return
        End Try

        If Not launchedProcess.IsGuardedByJob Then
            AppendServerLog("[Prelude] Note: Windows didn't allow tying llama-server to Prelude. It is still stopped when Prelude exits normally, but might keep running if Prelude crashes.")
        End If
        ApplyServerPriority()

        ' Wait for "loaded" (or for the process to end, or for Stop).
        runningServerUrl = targetServerUrl
        runningServerApiKey = launchApiKey
        Dim isReady As Boolean
        Try
            isReady = Await launchedProcess.WaitUntilReadyAsync(runningServerUrl & HealthPath, launchCancellation.Token)
        Catch ex As OperationCanceledException
            isReady = False
        Catch ex As Exception
            AppendServerLog("[Prelude] Error while waiting for llama-server: " & ex.Message)
            If thisLaunchId = serverLaunchId Then StopServer()
            Return
        Finally
            If Object.ReferenceEquals(serverStartCancellation, launchCancellation) Then
                ResetStartCancellation()
            End If
        End Try

        If isReady AndAlso thisLaunchId = serverLaunchId AndAlso currentServerState = ServerState.Loading Then
            ' llama-server has read the password file by now - remove it so it doesn't sit on disk.
            DeleteApiKeyFile()
            SetServerState(ServerState.Running)
            AppendServerLog("[Prelude] Model loaded - chat page: " & runningServerUrl & "/")
            ShowNotification("Model loaded", model.DisplayName & " is ready." &
                             If(currentAppSettings.BroadcastEnabled, " Broadcasting on your network.", String.Empty))
            If currentAppSettings.OpenChatWhenLoaded Then OpenChatPage()
        End If
        ' If it wasn't ready, either Stop was pressed or the process ended; both are handled elsewhere.
    End Function

    ''' <summary>Removes the Broadcast password file (llama-server only reads it while starting up).</summary>
    Private Shared Sub DeleteApiKeyFile()
        Try
            If File.Exists(AppPaths.ApiKeyFile) Then File.Delete(AppPaths.ApiKeyFile)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Debug.WriteLine("Could not delete the API key file: " & ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Ends any llama-server.exe from this Prelude folder's own "llama" subfolder that is already running
    ''' when Prelude starts (left behind by an older Prelude version that crashed). Shared custom llama.cpp
    ''' folders are left alone so a second copy of Prelude running elsewhere isn't interrupted.
    ''' </summary>
    Private Sub StopLeftoverServers()
        Dim defaultServerPath = Path.Combine(AppPaths.DefaultLlamaFolder, AppPaths.LlamaServerExeName)
        Dim processName = Path.GetFileNameWithoutExtension(AppPaths.LlamaServerExeName)

        For Each runningProcess In Process.GetProcessesByName(processName)
            Using runningProcess
                Try
                    Dim runningPath = runningProcess.MainModule.FileName
                    If String.Equals(defaultServerPath, runningPath, StringComparison.OrdinalIgnoreCase) Then
                        Dim stoppedId = runningProcess.Id
                        runningProcess.Kill()
                        runningProcess.WaitForExit(1500)
                        AppendServerLog("[Prelude] Stopped a llama-server left running by an earlier session (process " & stoppedId & ").")
                    End If
                Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is InvalidOperationException
                    ' Not ours to inspect (e.g. run as administrator) or already gone - leave it alone.
                End Try
            End Using
        Next
    End Sub

    ''' <summary>
    ''' Stops and starts the model again with the current settings (used when Web Access is switched
    ''' while a model is running, since llama-server only reads its tool servers at start-up).
    ''' </summary>
    Private Async Function RestartServerAsync() As Task
        StopServer()
        Await StartServerAsync()
    End Function

    ''' <summary>Logs whether web tools are on, and warns if this llama.cpp is too old for them.</summary>
    Private Sub ReportWebAccessStatus(plan As ServerLaunchPlan)
        If Not currentAppSettings.WebAccessEnabled Then Return

        If plan.WebAccessUnsupported Then
            AppendServerLog("[Prelude] Web Access is on, but this llama.cpp version can't load tool servers - starting without web tools.")
            MessageDialog.ShowMessage(Me, "Web Access needs a newer llama.cpp",
                "This llama.cpp version doesn't support tool servers (--mcp-servers-config), so the model will start without web access." &
                Environment.NewLine & Environment.NewLine &
                "Update it under Advanced Settings > llama.cpp & Folders > Check for updates / Re-download.")
            Return
        End If

        AppendServerLog("[Prelude] Web Access on: the model can use web_search and web_fetch_page (" &
                        WebSearchProviderOption.FindById(currentAppSettings.WebSearchProvider).DisplayName & ").")
        If Not currentLaunchSettings.UseJinja Then
            AppendServerLog("[Prelude] Note: 'Use the model's chat template' is off - most models can't call tools without it.")
        End If
    End Sub

    ''' <summary>Stops llama-server (on purpose) and resets the buttons.</summary>
    Private Sub StopServer()
        isStoppingServerOnPurpose = True
        serverLaunchId += 1
        ResetStartCancellation()
        ReleaseServerProcess()
        DeleteApiKeyFile()
        runningServerApiKey = String.Empty
        SetServerState(ServerState.Stopped)
        AppendServerLog("[Prelude] Server stopped.")
    End Sub

    ''' <summary>Cancels and disposes the start-up cancellation token source, if one exists.</summary>
    Private Sub ResetStartCancellation()
        If serverStartCancellation Is Nothing Then Return
        Dim cts = serverStartCancellation
        serverStartCancellation = Nothing
        Try
            cts.Cancel()
        Catch ex As ObjectDisposedException
        End Try
        cts.Dispose()
    End Sub

    ''' <summary>Stops and disposes the process object.</summary>
    Private Sub ReleaseServerProcess()
        If serverProcess Is Nothing Then Return
        RemoveHandler serverProcess.OutputReceived, AddressOf OnServerOutputReceived
        RemoveHandler serverProcess.Exited, AddressOf OnServerExited
        serverProcess.Dispose()
        serverProcess = Nothing
    End Sub

    ''' <summary>llama-server ended by itself (background thread) - report it on the UI thread.</summary>
    Private Sub OnServerExited(exitCode As Integer)
        Dispatcher.InvokeAsync(Sub() HandleUnexpectedServerExit(exitCode))
    End Sub

    Private Sub HandleUnexpectedServerExit(exitCode As Integer)
        If isStoppingServerOnPurpose OrElse Not IsServerActive Then Return

        Dim wasLoading = (currentServerState = ServerState.Loading)
        serverLaunchId += 1
        ResetStartCancellation()
        ReleaseServerProcess()
        DeleteApiKeyFile()
        runningServerApiKey = String.Empty
        SetServerState(ServerState.Stopped)
        AppendServerLog("[Prelude] llama-server exited (code " & exitCode & ").")

        Dim problemTitle = If(wasLoading, "The model failed to load", "The model stopped")
        ShowNotification(problemTitle, "llama-server closed unexpectedly - see the Server Log in Prelude.")

        ' A dialog needs a visible window; while Prelude is in the tray the notification has to do.
        If Not IsWindowOnScreen() Then Return
        Dim showLog = MessageDialog.ShowMessage(Me, problemTitle,
            "llama-server closed unexpectedly. The Server Log shows why (for example: not enough memory, an unsupported model file, or the port is already in use).",
            "Show log", "Close")
        If showLog Then ShowServerLogPage()
    End Sub

    ''' <summary>Updates the Run button, chat button and anything that must not change while a model runs.</summary>
    Private Sub SetServerState(newState As ServerState)
        currentServerState = newState

        Select Case newState
            Case ServerState.Stopped
                run_model_icon.Text = CStr(FindResource("GlyphPlay"))
                run_model_label.Text = RunCaption
                run_model.ToolTip = "Run the selected model"
            Case ServerState.Loading
                run_model_icon.Text = CStr(FindResource("GlyphStop"))
                run_model_label.Text = LoadingCaption
                run_model.ToolTip = "Loading the model - click to cancel"
            Case ServerState.Running
                run_model_icon.Text = CStr(FindResource("GlyphStop"))
                run_model_label.Text = StopCaption
                run_model.ToolTip = "Stop the model"
        End Select

        ' Chat only makes sense once the model has loaded.
        open_model_chat.IsEnabled = (newState = ServerState.Running)
        open_model_chat.ToolTip = If(newState = ServerState.Running,
                                     "Open chat in your browser (" & runningServerUrl & ")",
                                     "Open chat in your browser (available once a model is running)")

        ' The model can't be swapped while it's in use.
        model_selector.IsEnabled = (newState = ServerState.Stopped)

        ' Broadcast page shows whether the model is currently reachable from other devices.
        UpdateBroadcastStatus()

        ' Loading percentage: shown only while loading.
        If newState = ServerState.Loading Then
            StartLoadProgress()
        Else
            StopLoadProgress()
        End If

        ' Application options that depend on whether a model is loaded.
        UpdateSleepPrevention()
        UpdateIdleCheckTimer()
        UpdateTrayMenu()
    End Sub

#End Region

#Region "Loading percentage"

    ''' <summary>Shows "Loading <model>... 0%" and starts updating it.</summary>
    Private Sub StartLoadProgress()
        loadPercentShown = 0
        ShowLoadProgress(loadPercentShown)
        If loadProgressTimer Is Nothing Then
            loadProgressTimer = New DispatcherTimer With {.Interval = LoadProgressInterval}
            AddHandler loadProgressTimer.Tick, AddressOf OnLoadProgressTick
        End If
        loadProgressTimer.Start()
    End Sub

    ''' <summary>Stops updating and clears the percentage from the title bar, taskbar and tray.</summary>
    Private Sub StopLoadProgress()
        If loadProgressTimer IsNot Nothing Then loadProgressTimer.Stop()
        title_bar_loading_text.Visibility = Visibility.Collapsed
        title_bar_loading_text.Text = String.Empty
        If TaskbarItemInfo IsNot Nothing Then TaskbarItemInfo.ProgressState = TaskbarItemProgressState.None
    End Sub

    ''' <summary>Works out the current estimate and shows it (it only ever goes up).</summary>
    Private Sub OnLoadProgressTick(sender As Object, e As EventArgs)
        If currentServerState <> ServerState.Loading Then
            StopLoadProgress()
            Return
        End If

        Dim memoryInUse = If(serverProcess Is Nothing, 0L, serverProcess.MemoryInUseBytes)
        Dim estimatedPercent = 0
        If loadingModelSizeBytes > 0 Then
            estimatedPercent = CInt(Math.Floor(100.0 * memoryInUse / loadingModelSizeBytes))
        End If
        estimatedPercent = Math.Min(MaximumEstimatedLoadPercent, Math.Max(0, estimatedPercent))

        If estimatedPercent > loadPercentShown Then
            loadPercentShown = estimatedPercent
            ShowLoadProgress(loadPercentShown)
        End If
    End Sub

    ''' <summary>
    ''' Puts the percentage in the title bar ("Loading Qwen3 8B... 42%"), on the taskbar button (as
    ''' Windows' green progress fill) and in the tray tooltip.
    ''' </summary>
    Private Sub ShowLoadProgress(percent As Integer)
        title_bar_loading_text.Text = "Loading " & loadingModelName & "...  " & percent & "%"
        title_bar_loading_text.Visibility = Visibility.Visible

        If TaskbarItemInfo Is Nothing Then TaskbarItemInfo = New TaskbarItemInfo()
        TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Normal
        TaskbarItemInfo.ProgressValue = percent / 100.0

        UpdateTrayMenu()
    End Sub

#End Region

#Region "While a model runs: priority, staying awake, unloading when idle"

    ''' <summary>Gives the running llama-server the priority chosen on the Application page.</summary>
    Private Sub ApplyServerPriority()
        If serverProcess Is Nothing Then Return
        serverProcess.SetPriority(ApplicationOptions.ToProcessPriority(currentAppSettings.ServerPriority))
    End Sub

    ''' <summary>Keeps Windows awake while a model is loading / running (if that option is on).</summary>
    Private Sub UpdateSleepPrevention()
        If IsServerActive AndAlso currentAppSettings.KeepAwakeWhileRunning Then
            SleepBlocker.Prevent()
        Else
            SleepBlocker.Allow()
        End If
    End Sub

    ''' <summary>Starts or stops the idle check to match the server state and the "Unload when idle" option.</summary>
    Private Sub UpdateIdleCheckTimer()
        Dim isNeeded = (currentServerState = ServerState.Running) AndAlso currentAppSettings.IdleStopMinutes > 0

        If Not isNeeded Then
            If idleCheckTimer IsNot Nothing Then
                idleCheckTimer.Stop()
                idleCheckTimer = Nothing
            End If
            Return
        End If

        If idleCheckTimer Is Nothing Then
            ' Count idle time from now (not from before the option was switched on).
            Interlocked.Exchange(lastServerActivityTicks, DateTime.UtcNow.Ticks)
            idleCheckTimer = New DispatcherTimer With {.Interval = IdleCheckInterval}
            AddHandler idleCheckTimer.Tick, AddressOf OnIdleCheckTick
            idleCheckTimer.Start()
        End If
    End Sub

    ''' <summary>
    ''' Every IdleCheckInterval: if llama-server hasn't printed anything for the idle time AND isn't
    ''' generating right now (asked via /slots, for very long replies), unload the model.
    ''' </summary>
    Private Async Sub OnIdleCheckTick(sender As Object, e As EventArgs)
        If isIdleCheckRunning OrElse currentServerState <> ServerState.Running Then Return
        Dim cappedMinutes = Math.Min(Math.Max(0, currentAppSettings.IdleStopMinutes), AppSettings.MaximumIdleStopMinutes)
        If cappedMinutes <= 0 Then Return
        Dim idleLimit = TimeSpan.FromMinutes(cappedMinutes)
        Dim lastActivityUtc As New DateTime(Interlocked.Read(lastServerActivityTicks), DateTimeKind.Utc)
        If DateTime.UtcNow - lastActivityUtc < idleLimit Then Return

        isIdleCheckRunning = True
        Try
            Dim isGenerating = Await LlamaServerProcess.IsGeneratingAsync(runningServerUrl, runningServerApiKey)
            If isGenerating Then
                Interlocked.Exchange(lastServerActivityTicks, DateTime.UtcNow.Ticks)
                Return
            End If
        Finally
            isIdleCheckRunning = False
        End Try

        ' Still idle (and still running after the await) - unload.
        If currentServerState <> ServerState.Running Then Return
        AppendServerLog("[Prelude] The model was idle for " & currentAppSettings.IdleStopMinutes & " minutes, so it was unloaded to free memory.")
        StopServer()
        ShowNotification("Model unloaded", "It hadn't been used for " & currentAppSettings.IdleStopMinutes & " minutes. Press Run to load it again.")
    End Sub

    ''' <summary>
    ''' http://host:port for the browser (a "listen everywhere" host becomes 127.0.0.1; IPv6 gets [brackets]).
    ''' Returns Nothing if the host and port don't form a valid HTTP URL.
    ''' </summary>
    Private Shared Function TryBuildServerUrl(effectiveHost As String, port As Integer) As String
        If port < 1 OrElse port > 65535 Then Return Nothing
        Dim host = If(effectiveHost, String.Empty).Trim().Trim("["c, "]"c)
        If ListenOnAllAddresses.Contains(host) Then host = LocalBrowseHost
        If host.Contains(":") Then host = "[" & host & "]"

        Dim candidate = "http://" & host & ":" & port
        Dim parsed As Uri = Nothing
        If Not Uri.TryCreate(candidate & "/", UriKind.Absolute, parsed) Then Return Nothing
        Return candidate
    End Function

#End Region

#Region "Model chat button"

    ''' <summary>Opens llama-server's chat page.</summary>
    Private Sub OnOpenModelChatClick(sender As Object, e As RoutedEventArgs) Handles open_model_chat.Click
        OpenChatPage()
    End Sub

    ''' <summary>Opens the chat page in its own window (the default), or as a browser tab if "Open chat in your default browser" is on.</summary>
    Private Sub OpenChatPage()
        If currentServerState <> ServerState.Running Then Return
        Dim openInOwnWindow = Not currentAppSettings.OpenChatInDefaultBrowser
        Dim failure = ChatLauncher.Open(runningServerUrl & "/", openInOwnWindow)
        If failure.Length > 0 Then MessageDialog.ShowMessage(Me, "Couldn't open the chat", runningServerUrl & "/" & Environment.NewLine & failure)
    End Sub

#End Region

#Region "Server log"

    ''' <summary>A line from llama-server (background thread) - add it on the UI thread.
    ''' Any output also counts as "the model is being used" for the idle check.</summary>
    Private Sub OnServerOutputReceived(line As String)
        Interlocked.Exchange(lastServerActivityTicks, DateTime.UtcNow.Ticks)
        Dispatcher.InvokeAsync(Sub() AppendServerLog(line))
    End Sub

    ''' <summary>Adds a line to the log (and the log file, if on), keeping it scrolled to the bottom and within size.</summary>
    Private Sub AppendServerLog(line As String)
        If hasShutDown Then Return

        If currentAppSettings IsNot Nothing AndAlso currentAppSettings.SaveServerLogToFile Then
            If serverLogFile Is Nothing Then serverLogFile = New ServerLogFile()
            serverLogFile.WriteLine(line)
        End If

        Dim lineWithBreak = line & Environment.NewLine
        server_log_text.AppendText(lineWithBreak)
        serverLogCharCount += lineWithBreak.Length
        If serverLogCharCount > MaxLogCharacters Then
            Dim currentText = server_log_text.Text
            If currentText.Length > MaxLogCharacters Then
                ' Keep the newest half.
                Dim keptText = currentText.Substring(currentText.Length - MaxLogCharacters \ 2)
                server_log_text.Text = keptText
                serverLogCharCount = keptText.Length
            Else
                serverLogCharCount = currentText.Length
            End If
        End If
        server_log_text.ScrollToEnd()
    End Sub

    ''' <summary>Opens Advanced Settings on the Application page, scrolled down to the Server Log.</summary>
    Private Sub ShowServerLogPage()
        ShowAdvancedSection(nav_application)
        ScrollToServerLog()
    End Sub

    ''' <summary>Scrolls the Application page so the Server Log section is at the top (after the page has been laid out).</summary>
    Private Sub ScrollToServerLog()
        Dispatcher.InvokeAsync(
            Sub()
                Try
                    ' Where the "Server Log" heading is now, relative to the visible part of the page.
                    Dim logTop = server_log_section.TransformToAncestor(page_application).Transform(New Point(0, 0)).Y
                    page_application.ScrollToVerticalOffset(page_application.VerticalOffset + logTop)
                Catch ex As InvalidOperationException
                    ' The page isn't on screen (e.g. the window is hidden in the tray) - nothing to scroll.
                End Try
            End Sub, DispatcherPriority.Loaded)
    End Sub

    ''' <summary>Opens the Advanced Settings panel (if closed) on the given section.</summary>
    Private Sub ShowAdvancedSection(navItem As RadioButton)
        If Not advanced_settings.IsChecked.GetValueOrDefault(False) Then
            advanced_settings.IsChecked = True
            SetAdvancedPanelExpanded(True)
        End If
        SelectSection(navItem)
    End Sub

    Private Sub OnCopyServerLogClick(sender As Object, e As RoutedEventArgs) Handles copy_server_log.Click
        If server_log_text.Text.Length = 0 Then Return
        Try
            Clipboard.SetText(server_log_text.Text)
        Catch ex As Runtime.InteropServices.COMException
            ' The clipboard is briefly locked by another program - rare; just tell the user.
            MessageDialog.ShowMessage(Me, "Couldn't copy", "The clipboard is busy - please try again.")
        End Try
    End Sub

    Private Sub OnClearServerLogClick(sender As Object, e As RoutedEventArgs) Handles clear_server_log.Click
        server_log_text.Clear()
        serverLogCharCount = 0
    End Sub

    ''' <summary>Opens logs\llama-server.log in the default text editor.</summary>
    Private Sub OnOpenServerLogFileClick(sender As Object, e As RoutedEventArgs) Handles open_server_log_file.Click
        If Not File.Exists(ServerLogFile.CurrentLogPath) Then
            MessageDialog.ShowMessage(Me, "No log file yet",
                "Turn on 'Save the server log to a file' above; the file is created with the next log line." &
                Environment.NewLine & ServerLogFile.CurrentLogPath)
            Return
        End If
        Try
            Using startedProcess = Process.Start(New ProcessStartInfo(ServerLogFile.CurrentLogPath) With {.UseShellExecute = True})
            End Using
        Catch ex As ComponentModel.Win32Exception
            MessageDialog.ShowMessage(Me, "Couldn't open the log file", ex.Message)
        End Try
    End Sub

#End Region

End Class
