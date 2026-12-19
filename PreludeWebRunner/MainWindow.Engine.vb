' =====================================================================
'  MainWindow.Engine.vb   (part of the MainWindow class)
'  ---------------------------------------------------------------------
'  The "llama.cpp & Folders" page and start-up checks:
'    * llama.cpp: start-up check + setup dialog, download / re-download,
'      check for updates, custom folder, build type
'    * models folder: choose / default / open / rescan, and filling the
'      model dropdown (names, sizes and order follow the Model list
'      options on the Application page)
'    * server address (host / port)
'    * the automatic llama.cpp update check when Prelude starts
'  Saved in app_config.json via currentAppSettings.
' =====================================================================

Imports System.IO
Imports System.Threading
Imports System.Windows.Input

Partial Class MainWindow

#Region "Engine state"

    ''' <summary>App-wide settings (folders, build, host/port, Application page), loaded from app_config.json
    ''' in the window's constructor.</summary>
    Private currentAppSettings As AppSettings

    ''' <summary>Models found by the last scan, kept so the list can be re-shown (names / sizes / order)
    ''' without scanning the folder again.</summary>
    Private lastFoundModels As New List(Of ModelEntry)()

    ''' <summary>Separator between a model's name and its size in the dropdown.</summary>
    Private Const ModelSizeSeparator As String = "  ·  "

    ''' <summary>Shown in the dropdown when the models folder has no .gguf files. The dropdown is made
    ''' wide enough to show all of it (see FitModelSelectorToPlaceholder).</summary>
    Private Const NoModelsPlaceholderText As String = "No models found - see Advanced Settings"

    ''' <summary>Set while a llama.cpp download is running (lets the button cancel it).</summary>
    Private llamaDownloadCancellation As CancellationTokenSource

    ''' <summary>True while controls are being filled from settings, so their change events don't re-save.</summary>
    Private isLoadingEngineSettings As Boolean

    ''' <summary>Counters used to ignore out-of-date background version checks and model folder scans.</summary>
    Private llamaStatusRefreshId As Integer
    Private modelListRefreshId As Integer

    ''' <summary>Button captions that change with state.</summary>
    Private Const DownloadLatestCaption As String = "Download latest"
    Private Const RedownloadCaption As String = "Re-download (force)"
    Private Const CancelDownloadCaption As String = "Cancel download"

#End Region

    ''' <summary>Fills the engine page from the app settings. Called on load (before the model list) and after an import.</summary>
    Private Sub InitialiseEngineSection()
        isLoadingEngineSettings = True
        Try
            llama_build_selector.ItemsSource = LlamaBuildOption.All
            llama_build_selector.SelectedItem = LlamaBuildOption.FindById(currentAppSettings.LlamaBuildId)
            server_host_text.Text = currentAppSettings.ServerHost
            server_port_box.Value = currentAppSettings.ServerPort
        Finally
            isLoadingEngineSettings = False
        End Try

        RefreshLlamaStatus()
    End Sub

    ''' <summary>Once the window is on screen: offer to set up llama.cpp if it's missing.</summary>
    Private Sub OnWindowContentRendered(sender As Object, e As EventArgs) Handles Me.ContentRendered
        If File.Exists(currentAppSettings.GetLlamaServerPath()) Then Return

        ' Started straight into the tray: a dialog would have no visible window, so just say so.
        If Not IsWindowOnScreen() Then
            ShowNotification("llama.cpp isn't set up yet", "Open Prelude from the tray to download it.")
            Return
        End If
        ShowLlamaSetupDialog()
    End Sub

#Region "llama.cpp: setup dialog"

    ''' <summary>Shows the setup dialog and carries out the user's choice.</summary>
    Private Sub ShowLlamaSetupDialog()
        Dim dialog As New LlamaSetupDialog(currentAppSettings)
        If IsWindowOnScreen() Then
            dialog.Owner = Me
        Else
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen
        End If
        dialog.ShowDialog()

        Select Case dialog.Choice
            Case LlamaSetupChoice.Downloaded
                ' Downloads always go to the default folder, so switch to it.
                currentAppSettings.CustomLlamaFolder = String.Empty
                SaveAppSettings()
                llama_download_status.Text = "Installed llama.cpp " & dialog.InstalledReleaseTag & "."
                RefreshLlamaStatus()
                RefreshFirewallStatus()
            Case LlamaSetupChoice.UseOwnFolder
                ChooseCustomLlamaFolder()
            Case LlamaSetupChoice.OpenGitHubPage
                OpenInBrowser(LlamaCppInstaller.ReleasesPageUrl)
                MessageDialog.ShowMessage(Me, "Manual install",
                    "Download the Windows zip for your hardware (e.g. ...-bin-win-cpu-x64.zip), unzip it into a folder called ""llama"" next to Prelude:" &
                    Environment.NewLine & AppPaths.DefaultLlamaFolder & Environment.NewLine &
                    "or anywhere you like, then choose it under Advanced Settings > llama.cpp & Folders > 'Use my own folder'.")
        End Select
    End Sub

#End Region

#Region "llama.cpp: status, download, updates"

    ''' <summary>Updates the llama.cpp status lines (version lookup runs in the background).</summary>
    Private Async Sub RefreshLlamaStatus()
        llamaStatusRefreshId += 1
        Dim thisRefreshId = llamaStatusRefreshId

        Dim llamaFolder = currentAppSettings.GetLlamaFolder()
        Dim isInstalled = File.Exists(currentAppSettings.GetLlamaServerPath())

        llama_folder_text.Text = "Folder: " & llamaFolder &
                                 If(currentAppSettings.IsUsingCustomLlamaFolder, "  (your own folder)", "  (default)")
        If llamaDownloadCancellation Is Nothing Then
            download_llama.Content = If(isInstalled, RedownloadCaption, DownloadLatestCaption)
        End If

        If Not isInstalled Then
            llama_status_text.Text = "Not installed - " & AppPaths.LlamaServerExeName & " was not found in this folder."
            Return
        End If

        llama_status_text.Text = "Installed - checking version..."
        Dim installedTag = Await Task.Run(Function() LlamaCppInstaller.GetInstalledReleaseTag(llamaFolder))
        If thisRefreshId <> llamaStatusRefreshId Then Return

        Dim installInfo = LlamaCppInstaller.ReadInstallInfo(llamaFolder)
        Dim buildName = If(installInfo Is Nothing, String.Empty, "  ·  " & LlamaBuildOption.FindById(installInfo.BuildId).DisplayName)
        llama_status_text.Text = "Installed: " & If(String.IsNullOrEmpty(installedTag), "version unknown", installedTag) & buildName
    End Sub

    ''' <summary>Compares the installed release with the latest on GitHub.</summary>
    Private Async Sub OnCheckLlamaUpdateClick(sender As Object, e As RoutedEventArgs) Handles check_llama_update.Click
        If llamaDownloadCancellation IsNot Nothing Then Return
        check_llama_update.IsEnabled = False
        llama_download_status.Text = "Checking GitHub for the latest release..."
        Try
            Dim llamaFolder = currentAppSettings.GetLlamaFolder()
            Dim latestRelease = Await LlamaCppInstaller.GetLatestReleaseAsync(GetChosenLlamaBuild(), CancellationToken.None)
            Dim installedTag = Await Task.Run(Function() LlamaCppInstaller.GetInstalledReleaseTag(llamaFolder))

            ' If a download was started while the check was running, don't overwrite its progress message.
            If llamaDownloadCancellation IsNot Nothing Then Return

            If String.IsNullOrEmpty(installedTag) Then
                llama_download_status.Text = "Latest release: " & latestRelease.BuildTag & ". Installed version unknown or not installed - use '" &
                                             CStr(download_llama.Content) & "' to install it."
            ElseIf LlamaCppInstaller.IsNewerRelease(latestRelease.BuildTag, installedTag) Then
                llama_download_status.Text = "Update available: " & latestRelease.BuildTag & " (you have " & installedTag &
                                             "). Use '" & RedownloadCaption & "' to install it."
            Else
                llama_download_status.Text = "Up to date (" & installedTag & ")."
            End If
        Catch ex As Exception
            If llamaDownloadCancellation Is Nothing Then
                llama_download_status.Text = "Couldn't check for updates: " & ex.Message
            End If
        Finally
            check_llama_update.IsEnabled = (llamaDownloadCancellation Is Nothing)
        End Try
    End Sub

    ''' <summary>The build type chosen in the llama.cpp & Folders page (CPU, Vulkan, CUDA...).</summary>
    Private Function GetChosenLlamaBuild() As LlamaBuildOption
        Return LlamaBuildOption.FindById(currentAppSettings.LlamaBuildId)
    End Function

    ''' <summary>Downloads the latest build into the default folder (or cancels a running download).</summary>
    Private Async Sub OnDownloadLlamaClick(sender As Object, e As RoutedEventArgs) Handles download_llama.Click
        ' Second click while downloading = cancel.
        If llamaDownloadCancellation IsNot Nothing Then
            llamaDownloadCancellation.Cancel()
            Return
        End If

        If IsServerActive Then
            MessageDialog.ShowMessage(Me, "Model is running", "Stop the running model first - its llama.cpp files are in use.")
            Return
        End If

        Dim build = TryCast(llama_build_selector.SelectedItem, LlamaBuildOption)
        If build Is Nothing Then Return

        llamaDownloadCancellation = New CancellationTokenSource()
        SetLlamaDownloadBusy(True)
        Dim progressReporter As New Progress(Of InstallProgress)(AddressOf ShowLlamaDownloadProgress)

        Try
            Dim installedTag = Await LlamaCppInstaller.DownloadAndInstallLatestAsync(
                build, AppPaths.DefaultLlamaFolder, progressReporter, llamaDownloadCancellation.Token)
            currentAppSettings.CustomLlamaFolder = String.Empty
            SaveAppSettings()
            llama_download_status.Text = "Installed llama.cpp " & installedTag & " (" & build.DisplayName & ")."
            RefreshFirewallStatus()
        Catch ex As OperationCanceledException
            llama_download_status.Text = "Download cancelled - nothing was changed."
        Catch ex As Exception
            llama_download_status.Text = "Download failed: " & ex.Message
        Finally
            llamaDownloadCancellation.Dispose()
            llamaDownloadCancellation = Nothing
            SetLlamaDownloadBusy(False)
            RefreshLlamaStatus()
        End Try
    End Sub

    ''' <summary>Shows a progress update (runs on the UI thread via Progress(Of T)).</summary>
    Private Sub ShowLlamaDownloadProgress(update As InstallProgress)
        llama_download_status.Text = update.Message
        llama_download_progress.IsIndeterminate = Not update.Fraction.HasValue
        If update.Fraction.HasValue Then llama_download_progress.Value = update.Fraction.Value * llama_download_progress.Maximum
    End Sub

    ''' <summary>While downloading: progress bar on, other llama buttons off, download button = Cancel.</summary>
    Private Sub SetLlamaDownloadBusy(isBusy As Boolean)
        llama_download_progress.Visibility = If(isBusy, Visibility.Visible, Visibility.Collapsed)
        check_llama_update.IsEnabled = Not isBusy
        choose_llama_folder.IsEnabled = Not isBusy
        use_default_llama_folder.IsEnabled = Not isBusy
        llama_build_selector.IsEnabled = Not isBusy
        If isBusy Then download_llama.Content = CancelDownloadCaption
    End Sub

    Private Sub OnLlamaBuildChanged(sender As Object, e As SelectionChangedEventArgs) Handles llama_build_selector.SelectionChanged
        If isLoadingEngineSettings Then Return
        Dim build = TryCast(llama_build_selector.SelectedItem, LlamaBuildOption)
        If build Is Nothing OrElse currentAppSettings Is Nothing Then Return
        currentAppSettings.LlamaBuildId = build.Id
        SaveAppSettings()
    End Sub

#End Region

#Region "llama.cpp: folders"

    Private Sub OnChooseLlamaFolderClick(sender As Object, e As RoutedEventArgs) Handles choose_llama_folder.Click
        ChooseCustomLlamaFolder()
    End Sub

    ''' <summary>Lets the user pick an existing llama.cpp folder; it must contain llama-server.exe.</summary>
    Private Sub ChooseCustomLlamaFolder()
        If IsServerActive Then
            MessageDialog.ShowMessage(Me, "Model is running", "Stop the running model before changing the llama.cpp folder.")
            Return
        End If

        Dim chosenFolder As String
        Try
            chosenFolder = FolderPicker.PickFolder(Me, "Choose your llama.cpp folder (the one containing llama-server.exe)",
                                                   currentAppSettings.GetLlamaFolder())
        Catch ex As Exception
            MessageDialog.ShowMessage(Me, "Couldn't open folder picker", ex.Message)
            Return
        End Try
        If chosenFolder Is Nothing Then Return

        If Not File.Exists(Path.Combine(chosenFolder, AppPaths.LlamaServerExeName)) Then
            MessageDialog.ShowMessage(Me, "llama-server.exe not found",
                                      "That folder doesn't contain " & AppPaths.LlamaServerExeName & ". Choose the folder you unzipped llama.cpp into.")
            Return
        End If

        currentAppSettings.CustomLlamaFolder = chosenFolder
        SaveAppSettings()
        llama_download_status.Text = "Now using your own llama.cpp folder."
        RefreshLlamaStatus()
        RefreshFirewallStatus()
    End Sub

    Private Sub OnUseDefaultLlamaFolderClick(sender As Object, e As RoutedEventArgs) Handles use_default_llama_folder.Click
        If IsServerActive Then
            MessageDialog.ShowMessage(Me, "Model is running", "Stop the running model before changing the llama.cpp folder.")
            Return
        End If
        currentAppSettings.CustomLlamaFolder = String.Empty
        SaveAppSettings()
        llama_download_status.Text = "Now using the default llama folder."
        RefreshLlamaStatus()
        RefreshFirewallStatus()
    End Sub

    Private Sub OnOpenLlamaFolderClick(sender As Object, e As RoutedEventArgs) Handles open_llama_folder.Click
        OpenFolderInExplorer(currentAppSettings.GetLlamaFolder())
    End Sub

    Private Sub OnOpenLlamaReleasesClick(sender As Object, e As RoutedEventArgs) Handles open_llama_releases.Click
        OpenInBrowser(LlamaCppInstaller.ReleasesPageUrl)
    End Sub

#End Region

#Region "Models folder and model list"

    ''' <summary>
    ''' Scans the models folder (in the background) and fills the model dropdown, re-selecting
    ''' the last used model if it's still there.
    ''' </summary>
    Private Async Function RefreshModelListAsync() As Task
        modelListRefreshId += 1
        Dim thisRefreshId = modelListRefreshId

        Dim modelsFolder = currentAppSettings.GetModelsFolder()

        ' Create the default folder so there's an obvious place to put models.
        If Not currentAppSettings.IsUsingCustomModelsFolder AndAlso Not Directory.Exists(modelsFolder) Then
            Try
                Directory.CreateDirectory(modelsFolder)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Debug.WriteLine("Could not create models folder: " & ex.Message)
            End Try
        End If

        models_folder_text.Text = "Folder: " & modelsFolder &
                                  If(currentAppSettings.IsUsingCustomModelsFolder, "  (your own folder)", "  (default)")
        models_found_text.Text = "Looking for models..."
        rescan_models.IsEnabled = False

        Dim foundModels = Await Task.Run(Function() ModelCatalog.FindModels(modelsFolder))
        ' Ignore an older scan if the user switched folders or started another rescan in the meantime.
        If thisRefreshId <> modelListRefreshId Then Return

        rescan_models.IsEnabled = True
        lastFoundModels = foundModels

        If foundModels.Count = 0 Then
            ' A greyed-out hint entry so the dropdown isn't just blank.
            Dim placeholder As New ModelEntry With {
                .DisplayName = NoModelsPlaceholderText,
                .IsPlaceholder = True
            }
            model_selector.ItemsSource = New List(Of ModelEntry) From {placeholder}
            model_selector.SelectedIndex = 0
            models_found_text.Text = "No .gguf models found in this folder (sub-folders are searched too)."
            UpdateTrayMenu()
            Return
        End If

        ShowModelList()
        models_found_text.Text = foundModels.Count & If(foundModels.Count = 1, " model found.", " models found.")
    End Function

    ''' <summary>
    ''' Fills the dropdown from the last scan, using the Model list options (clean names, sizes, order),
    ''' and re-selects the last used model. Called after a scan and whenever one of those options changes.
    ''' </summary>
    Private Sub ShowModelList()
        If lastFoundModels.Count = 0 Then Return

        ' Names: tidied or plain file names, optionally followed by the size.
        For Each model In lastFoundModels
            Dim baseName = If(currentAppSettings.UseCleanModelNames, model.FriendlyName, model.FileBaseName)
            model.DisplayName = baseName & If(currentAppSettings.ShowModelSizes, ModelSizeSeparator & ModelCatalog.FormatSize(model.SizeBytes), String.Empty)
        Next

        Dim orderedModels = SortModels(lastFoundModels)

        ' Keep the same model selected (by path - the entries are re-used, but this is clearer).
        Dim pathToSelect = currentAppSettings.LastModelPath
        model_selector.ItemsSource = orderedModels
        ' Redraw every entry, since the same entries may now show different names.
        model_selector.Items.Refresh()
        Dim modelToSelect = orderedModels.FirstOrDefault(Function(model) String.Equals(model.FullPath, pathToSelect, StringComparison.OrdinalIgnoreCase))
        model_selector.SelectedItem = If(modelToSelect, orderedModels.First())
        UpdateTrayMenu()
    End Sub

    ''' <summary>Puts the models in the order chosen under Application > Model list > Sort models by.</summary>
    Private Function SortModels(models As List(Of ModelEntry)) As List(Of ModelEntry)
        Dim byName As Func(Of ModelEntry, String) = Function(model) model.DisplayName
        Select Case currentAppSettings.ModelSortOrder
            Case ApplicationOptions.SortBySizeSmallestFirst
                Return models.OrderBy(Function(model) model.SizeBytes).ThenBy(byName, StringComparer.OrdinalIgnoreCase).ToList()
            Case ApplicationOptions.SortBySizeLargestFirst
                Return models.OrderByDescending(Function(model) model.SizeBytes).ThenBy(byName, StringComparer.OrdinalIgnoreCase).ToList()
            Case ApplicationOptions.SortByRecentlyUsed
                ' Position in the recently-run list; models never run go after them, by name.
                Dim recentPaths = currentAppSettings.RecentModelPaths
                Dim recentPosition As Func(Of ModelEntry, Integer) =
                    Function(model)
                        Dim position = recentPaths.FindIndex(Function(recentPath) String.Equals(recentPath, model.FullPath, StringComparison.OrdinalIgnoreCase))
                        Return If(position < 0, Integer.MaxValue, position)
                    End Function
                Return models.OrderBy(recentPosition).ThenBy(byName, StringComparer.OrdinalIgnoreCase).ToList()
            Case Else
                Return models.OrderBy(byName, StringComparer.OrdinalIgnoreCase).ToList()
        End Select
    End Function

    ''' <summary>Remember the chosen model, show its details, and pre-select its preset family.</summary>
    Private Sub OnModelSelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles model_selector.SelectionChanged
        Dim model = TryCast(model_selector.SelectedItem, ModelEntry)
        If model Is Nothing OrElse currentAppSettings Is Nothing Then Return

        If model.IsPlaceholder Then
            model_selector.ToolTip = "Put .gguf model files in the models folder, or choose a folder in Advanced Settings > llama.cpp & Folders."
            UpdateAutoUseDescription()
            RefreshVisionFileChoices()
            Return
        End If

        model_selector.ToolTip = model.FullPath & Environment.NewLine & ModelCatalog.FormatSize(model.SizeBytes) &
                                 If(model.HasVisionProjector, "  ·  vision file found (can see images)", String.Empty)
        currentAppSettings.LastModelPath = model.FullPath
        SaveAppSettings()
        SelectPresetFamilyForModel(model)
        RefreshVisionFileChoices()
    End Sub

    Private Async Sub OnChooseModelsFolderClick(sender As Object, e As RoutedEventArgs) Handles choose_models_folder.Click
        Dim chosenFolder As String
        Try
            chosenFolder = FolderPicker.PickFolder(Me, "Choose your models folder", currentAppSettings.GetModelsFolder())
        Catch ex As Exception
            MessageDialog.ShowMessage(Me, "Couldn't open folder picker", ex.Message)
            Return
        End Try
        If chosenFolder Is Nothing Then Return
        currentAppSettings.CustomModelsFolder = chosenFolder
        SaveAppSettings()
        Await RefreshModelListAsync()
    End Sub

    Private Async Sub OnUseDefaultModelsFolderClick(sender As Object, e As RoutedEventArgs) Handles use_default_models_folder.Click
        currentAppSettings.CustomModelsFolder = String.Empty
        SaveAppSettings()
        Await RefreshModelListAsync()
    End Sub

    Private Sub OnOpenModelsFolderClick(sender As Object, e As RoutedEventArgs) Handles open_models_folder.Click
        OpenFolderInExplorer(currentAppSettings.GetModelsFolder())
    End Sub

    Private Async Sub OnRescanModelsClick(sender As Object, e As RoutedEventArgs) Handles rescan_models.Click
        Await RefreshModelListAsync()
    End Sub

#End Region

#Region "Server address"

    ''' <summary>Saves the host when the box loses focus (empty = back to the default).</summary>
    Private Async Sub OnServerHostLostFocus(sender As Object, e As KeyboardFocusChangedEventArgs) Handles server_host_text.LostKeyboardFocus
        If isLoadingEngineSettings OrElse currentAppSettings Is Nothing Then Return
        Dim enteredHost = server_host_text.Text.Trim()
        If enteredHost.Length = 0 Then enteredHost = AppSettings.DefaultServerHost
        server_host_text.Text = enteredHost
        If String.Equals(enteredHost, currentAppSettings.ServerHost, StringComparison.OrdinalIgnoreCase) Then Return

        currentAppSettings.ServerHost = enteredHost
        SaveAppSettings()
        If IsServerActive AndAlso Not currentAppSettings.BroadcastEnabled Then
            Await OfferRestartAsync("Apply the new server address now?",
                "The running model has to restart to listen on " & enteredHost & ":" & currentAppSettings.ServerPort & ".")
        End If
    End Sub

    ''' <summary>Saves the port when changed via the arrows, Enter, or losing focus (empty = back to the saved value).</summary>
    Private Async Sub OnServerPortCommitted(sender As Object, e As EventArgs) Handles server_port_box.ValueCommitted
        If isLoadingEngineSettings OrElse currentAppSettings Is Nothing Then Return
        If Not server_port_box.Value.HasValue Then
            server_port_box.Value = currentAppSettings.ServerPort
            Return
        End If

        Dim newPort = CInt(server_port_box.Value.Value)
        If newPort = currentAppSettings.ServerPort Then Return
        currentAppSettings.ServerPort = newPort
        SaveAppSettings()
        RefreshConnectionDetails()
        RefreshFirewallStatus()
        If IsServerActive Then
            Await OfferRestartAsync("Apply the new port now?",
                "The running model has to restart to listen on port " & newPort & ".")
        End If
    End Sub

#End Region

#Region "Helpers"

    ''' <summary>Writes app_config.json; a failure is shown on the engine page rather than crashing.</summary>
    Private Sub SaveAppSettings()
        Try
            currentAppSettings.Save()
        Catch ex As Exception
            llama_download_status.Text = "Couldn't save settings to " & AppPaths.AppSettingsFile & ": " & ex.Message
        End Try
    End Sub

    ''' <summary>
    ''' "Check for llama.cpp updates" (Application page): when Prelude starts, at most once a day / week,
    ''' asks GitHub for the latest release. Only tells the user - nothing is downloaded without asking.
    ''' </summary>
    Private Async Function CheckForLlamaUpdateOnStartupAsync() As Task
        Dim interval = ApplicationOptions.GetUpdateCheckInterval(currentAppSettings.UpdateCheckFrequency)
        If Not interval.HasValue Then Return
        Dim llamaFolder = currentAppSettings.GetLlamaFolder()
        If Not File.Exists(currentAppSettings.GetLlamaServerPath()) Then Return

        ' Checked recently enough?
        Dim lastCheck As DateTime
        If DateTime.TryParse(currentAppSettings.LastUpdateCheckUtc, Globalization.CultureInfo.InvariantCulture,
                             Globalization.DateTimeStyles.RoundtripKind, lastCheck) AndAlso
           DateTime.UtcNow - lastCheck < interval.Value Then
            Return
        End If

        Try
            Dim latestRelease = Await LlamaCppInstaller.GetLatestReleaseAsync(GetChosenLlamaBuild(), CancellationToken.None)
            Dim installedTag = Await Task.Run(Function() LlamaCppInstaller.GetInstalledReleaseTag(llamaFolder))
            currentAppSettings.LastUpdateCheckUtc = DateTime.UtcNow.ToString("o", Globalization.CultureInfo.InvariantCulture)
            SaveAppSettings()

            If String.IsNullOrEmpty(installedTag) OrElse Not LlamaCppInstaller.IsNewerRelease(latestRelease.BuildTag, installedTag) Then Return

            Dim updateText = "llama.cpp " & latestRelease.BuildTag & " is available (you have " & installedTag & ")."
            AppendServerLog("[Prelude] " & updateText)
            llama_download_status.Text = "Update available: " & latestRelease.BuildTag & " (you have " & installedTag &
                                         "). Use '" & RedownloadCaption & "' to install it."
            ShowNotification("llama.cpp update available", updateText)

            ' Offer to download now - but only if the window is visible, no download is already running, and no model is using the files.
            ' (Downloads go into the default "llama" folder, so this isn't offered while using your own folder.)
            If Not IsWindowOnScreen() OrElse IsServerActive OrElse llamaDownloadCancellation IsNot Nothing OrElse
               currentAppSettings.IsUsingCustomLlamaFolder Then Return
            Dim downloadNow = MessageDialog.ShowMessage(Me, "llama.cpp update available",
                updateText & " Download and install it now? (The current version is kept if anything goes wrong.)",
                "Download", "Later")
            If downloadNow AndAlso llamaDownloadCancellation Is Nothing AndAlso Not IsServerActive Then
                ShowAdvancedSection(nav_engine)
                OnDownloadLlamaClick(download_llama, New RoutedEventArgs())
            End If
        Catch ex As Exception
            ' No internet, GitHub busy, etc. - try again next time Prelude starts.
            Debug.WriteLine("Automatic update check failed: " & ex.Message)
        End Try
    End Function

    ''' <summary>Opens a web address in the default browser.</summary>
    Private Sub OpenInBrowser(url As String)
        Try
            Using startedProcess = Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
            End Using
        Catch ex As Exception
            MessageDialog.ShowMessage(Me, "Couldn't open the browser", url & Environment.NewLine & ex.Message)
        End Try
    End Sub

    ''' <summary>Opens a folder in File Explorer (if it exists).</summary>
    Private Sub OpenFolderInExplorer(folder As String)
        If Not Directory.Exists(folder) Then
            MessageDialog.ShowMessage(Me, "Folder not found", folder & " doesn't exist yet.")
            Return
        End If
        Try
            Using startedProcess = Process.Start(New ProcessStartInfo("explorer.exe", ServerArgumentsBuilder.QuoteArgument(folder)) With {.UseShellExecute = True})
            End Using
        Catch ex As Exception
            MessageDialog.ShowMessage(Me, "Couldn't open File Explorer", folder & Environment.NewLine & ex.Message)
        End Try
    End Sub

#End Region

End Class
