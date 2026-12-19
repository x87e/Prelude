' =====================================================================
'  MainWindow.Application.vb   (part of the MainWindow class)
'  ---------------------------------------------------------------------
'  The Application page (gear icon at the bottom of the rail): how
'  Prelude itself behaves. Every option is saved to app_config.json as
'  soon as it changes and takes effect straight away.
'
'    Startup & closing   - Start with Windows, start minimised, load the last
'                          model, close behaviour, confirm exit, remember position
'    System tray         - minimise to tray, notifications (see MainWindow.Tray.vb)
'    While a model runs  - priority, keep awake, unload when idle, open chat
'                          automatically / in its own window, restart behaviour
'                          (see MainWindow.Server.vb)
'    Appearance          - interface size, window background (MainWindow.xaml.vb)
'    Model list          - clean names, sizes, order (MainWindow.Engine.vb)
'    Updates & files     - update check, log file, open folder, export /
'                          import / reset
'
'  The Server Log is the last section of the same page (MainWindow.Server.vb).
' =====================================================================

Imports System.IO
Imports System.Security
Imports System.Windows.Input

Partial Class MainWindow

#Region "Application page state"

    ''' <summary>True while the controls are being filled from settings, so their change events don't re-save.</summary>
    Private isLoadingApplicationOptions As Boolean

    ''' <summary>File type filter for Export / Import settings.</summary>
    Private Const SettingsFileFilter As String = "Prelude settings (*.json)|*.json|All files (*.*)|*.*"
    Private Const DefaultExportFileName As String = "prelude-settings.json"

#End Region

    ''' <summary>Fills the Application page. Called once on load (after the other pages).</summary>
    Private Sub InitialiseApplicationPage()
        app_close_behaviour_selector.ItemsSource = ApplicationOptions.CloseBehaviourChoices
        app_priority_selector.ItemsSource = ApplicationOptions.PriorityChoices
        app_restart_behaviour_selector.ItemsSource = ApplicationOptions.RestartBehaviourChoices
        app_ui_scale_selector.ItemsSource = ApplicationOptions.UiScaleChoices
        app_model_sort_selector.ItemsSource = ApplicationOptions.ModelSortChoices
        app_update_check_selector.ItemsSource = ApplicationOptions.UpdateCheckChoices

        ' If Prelude was moved since "Start with Windows" was switched on, point the entry at this copy.
        Try
            StartupRegistration.RefreshPathIfEnabled()
        Catch ex As Exception When IsRegistryProblem(ex)
            Debug.WriteLine("Could not refresh the start-up entry: " & ex.Message)
        End Try

        LoadApplicationOptions()
    End Sub

    ''' <summary>Shows the saved values in every control on the page.</summary>
    Private Sub LoadApplicationOptions()
        isLoadingApplicationOptions = True
        Try
            Dim options = currentAppSettings
            app_start_with_windows_switch.IsChecked = IsStartWithWindowsOn()
            app_start_minimised_switch.IsChecked = options.StartMinimised
            app_load_last_model_switch.IsChecked = options.LoadLastModelOnStartup
            app_close_behaviour_selector.SelectedValue = options.CloseBehaviour
            app_confirm_exit_switch.IsChecked = options.ConfirmExitWhileRunning
            app_remember_window_switch.IsChecked = options.RememberWindowPosition

            app_minimise_to_tray_switch.IsChecked = options.MinimiseToTray
            app_notifications_switch.IsChecked = options.ShowNotifications

            app_priority_selector.SelectedValue = options.ServerPriority
            app_keep_awake_switch.IsChecked = options.KeepAwakeWhileRunning
            app_idle_stop_box.Value = options.IdleStopMinutes
            app_auto_open_chat_switch.IsChecked = options.OpenChatWhenLoaded
            app_chat_default_browser_switch.IsChecked = options.OpenChatInDefaultBrowser
            app_restart_behaviour_selector.SelectedValue = options.RestartBehaviour

            ShowThemeChoices()
            app_show_logo_switch.IsChecked = options.ShowLogo
            app_ui_scale_selector.SelectedValue = options.UiScalePercent.ToString(Globalization.CultureInfo.InvariantCulture)

            app_clean_names_switch.IsChecked = options.UseCleanModelNames
            app_show_sizes_switch.IsChecked = options.ShowModelSizes
            app_model_sort_selector.SelectedValue = options.ModelSortOrder

            app_update_check_selector.SelectedValue = options.UpdateCheckFrequency
            app_log_to_file_switch.IsChecked = options.SaveServerLogToFile
        Finally
            isLoadingApplicationOptions = False
        End Try
    End Sub

    ''' <summary>
    ''' Things that happen once everything has loaded: load the last model (if that option is on),
    ''' then the automatic llama.cpp update check.
    ''' </summary>
    Private Async Function RunStartupActionsAsync() As Task
        If currentAppSettings.LoadLastModelOnStartup AndAlso Not IsServerActive Then
            Dim selectedModel = TryCast(model_selector.SelectedItem, ModelEntry)
            Dim isLastModelSelected = selectedModel IsNot Nothing AndAlso Not selectedModel.IsPlaceholder AndAlso
                                      String.Equals(selectedModel.FullPath, currentAppSettings.LastModelPath, StringComparison.OrdinalIgnoreCase)
            If isLastModelSelected AndAlso File.Exists(currentAppSettings.GetLlamaServerPath()) Then
                AppendServerLog("[Prelude] Loading the last model on start-up (Application > Load the last model on start-up).")
                Await StartServerAsync()
            End If
        End If

        Await CheckForLlamaUpdateOnStartupAsync()
    End Function

    ''' <summary>
    ''' Restarts a running model so a change takes effect - asking first, restarting automatically or
    ''' leaving it until next time, as set under "When a change needs a restart".
    ''' </summary>
    Private Async Function OfferRestartAsync(question As String, explanation As String) As Task
        If Not IsServerActive Then Return

        Select Case currentAppSettings.RestartBehaviour
            Case ApplicationOptions.RestartNever
                AppendServerLog("[Prelude] Change saved - it applies the next time the model starts.")
            Case ApplicationOptions.RestartAutomatically
                AppendServerLog("[Prelude] Restarting the model so the change takes effect.")
                Await RestartServerAsync()
            Case Else
                Dim restartNow = MessageDialog.ShowMessage(Me, question, explanation, "Restart now", "Later")
                If restartNow Then Await RestartServerAsync()
        End Select
    End Function

#Region "Startup & closing"

    Private Sub OnStartWithWindowsClick(sender As Object, e As RoutedEventArgs) Handles app_start_with_windows_switch.Click
        Dim wanted = app_start_with_windows_switch.IsChecked.GetValueOrDefault(False)
        Try
            If wanted Then StartupRegistration.Enable() Else StartupRegistration.Disable()
            app_settings_status_text.Text = If(wanted, "Prelude will start when you sign in to Windows.", "Prelude won't start with Windows.")
        Catch ex As Exception When IsRegistryProblem(ex)
            MessageDialog.ShowMessage(Me, "Couldn't change the start-up setting", ex.Message)
        End Try
        ' Always show what the registry really says.
        app_start_with_windows_switch.IsChecked = IsStartWithWindowsOn()
    End Sub

    Private Sub OnStartMinimisedClick(sender As Object, e As RoutedEventArgs) Handles app_start_minimised_switch.Click
        currentAppSettings.StartMinimised = app_start_minimised_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
    End Sub

    Private Sub OnLoadLastModelClick(sender As Object, e As RoutedEventArgs) Handles app_load_last_model_switch.Click
        currentAppSettings.LoadLastModelOnStartup = app_load_last_model_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
    End Sub

    Private Sub OnCloseBehaviourChanged(sender As Object, e As SelectionChangedEventArgs) Handles app_close_behaviour_selector.SelectionChanged
        If isLoadingApplicationOptions OrElse app_close_behaviour_selector.SelectedValue Is Nothing Then Return
        currentAppSettings.CloseBehaviour = CStr(app_close_behaviour_selector.SelectedValue)
        SaveAppSettings()
        UpdateTrayIconVisibility()
    End Sub

    Private Sub OnConfirmExitClick(sender As Object, e As RoutedEventArgs) Handles app_confirm_exit_switch.Click
        currentAppSettings.ConfirmExitWhileRunning = app_confirm_exit_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
    End Sub

    Private Sub OnRememberWindowClick(sender As Object, e As RoutedEventArgs) Handles app_remember_window_switch.Click
        currentAppSettings.RememberWindowPosition = app_remember_window_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
    End Sub

#End Region

#Region "System tray & notifications"

    Private Sub OnMinimiseToTrayClick(sender As Object, e As RoutedEventArgs) Handles app_minimise_to_tray_switch.Click
        currentAppSettings.MinimiseToTray = app_minimise_to_tray_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
        UpdateTrayIconVisibility()
    End Sub

    Private Sub OnNotificationsClick(sender As Object, e As RoutedEventArgs) Handles app_notifications_switch.Click
        currentAppSettings.ShowNotifications = app_notifications_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
    End Sub

#End Region

#Region "While a model runs"

    Private Sub OnPriorityChanged(sender As Object, e As SelectionChangedEventArgs) Handles app_priority_selector.SelectionChanged
        If isLoadingApplicationOptions OrElse app_priority_selector.SelectedValue Is Nothing Then Return
        currentAppSettings.ServerPriority = CStr(app_priority_selector.SelectedValue)
        SaveAppSettings()
        ' Applies to a running model straight away.
        ApplyServerPriority()
    End Sub

    Private Sub OnKeepAwakeClick(sender As Object, e As RoutedEventArgs) Handles app_keep_awake_switch.Click
        currentAppSettings.KeepAwakeWhileRunning = app_keep_awake_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
        UpdateSleepPrevention()
    End Sub

    ''' <summary>Saves the idle minutes when changed via the arrows, Enter, or losing focus (blank = 0 = never).</summary>
    Private Sub OnIdleStopCommitted(sender As Object, e As EventArgs) Handles app_idle_stop_box.ValueCommitted
        If isLoadingApplicationOptions OrElse currentAppSettings Is Nothing Then Return
        Dim minutes = If(app_idle_stop_box.Value.HasValue, CInt(app_idle_stop_box.Value.Value), AppSettings.DefaultIdleStopMinutes)
        If minutes = currentAppSettings.IdleStopMinutes Then Return
        currentAppSettings.IdleStopMinutes = Math.Max(0, minutes)
        SaveAppSettings()
        ' Restart the idle timer so the new limit counts from now.
        If idleCheckTimer IsNot Nothing Then
            idleCheckTimer.Stop()
            idleCheckTimer = Nothing
        End If
        UpdateIdleCheckTimer()
    End Sub

    Private Sub OnAutoOpenChatClick(sender As Object, e As RoutedEventArgs) Handles app_auto_open_chat_switch.Click
        currentAppSettings.OpenChatWhenLoaded = app_auto_open_chat_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
    End Sub

    Private Sub OnChatDefaultBrowserClick(sender As Object, e As RoutedEventArgs) Handles app_chat_default_browser_switch.Click
        currentAppSettings.OpenChatInDefaultBrowser = app_chat_default_browser_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()

        ' Say where chat will open now - including when its own window isn't possible.
        If currentAppSettings.OpenChatInDefaultBrowser Then
            app_settings_status_text.Text = "Chat will open as a tab in your default browser."
        Else
            Dim browserPath = ChatLauncher.FindAppModeBrowser()
            app_settings_status_text.Text = If(browserPath Is Nothing,
                "Neither Microsoft Edge nor Google Chrome was found, so chat will still open in your default browser.",
                "Chat will open in its own window using " & Path.GetFileNameWithoutExtension(browserPath) & ".")
        End If
    End Sub

    Private Sub OnRestartBehaviourChanged(sender As Object, e As SelectionChangedEventArgs) Handles app_restart_behaviour_selector.SelectionChanged
        If isLoadingApplicationOptions OrElse app_restart_behaviour_selector.SelectedValue Is Nothing Then Return
        currentAppSettings.RestartBehaviour = CStr(app_restart_behaviour_selector.SelectedValue)
        SaveAppSettings()
    End Sub

#End Region

#Region "Appearance"

    ''' <summary>Fills the Theme dropdown with every theme found, and selects the one in use.</summary>
    Private Sub ShowThemeChoices()
        Dim wasLoading = isLoadingApplicationOptions
        isLoadingApplicationOptions = True
        Try
            Dim newNames = availableThemes.Select(Function(theme) theme.Name).ToList()
            Dim existingNames = TryCast(app_theme_selector.ItemsSource, List(Of String))
            If existingNames Is Nothing OrElse Not existingNames.SequenceEqual(newNames, StringComparer.OrdinalIgnoreCase) Then
                app_theme_selector.ItemsSource = newNames
            End If
            app_theme_selector.SelectedItem = activeTheme.Name
        Finally
            isLoadingApplicationOptions = wasLoading
        End Try
    End Sub

    ''' <summary>Shows / hides the large llama logo straight away.</summary>
    Private Sub OnShowLogoClick(sender As Object, e As RoutedEventArgs) Handles app_show_logo_switch.Click
        currentAppSettings.ShowLogo = app_show_logo_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
        ApplyLogoVisibility(adjustWindowWidth:=True)
    End Sub

    ''' <summary>
    ''' When the Theme dropdown opens, checks if app_themes.json was created or edited on disk so any
    ''' newly added custom themes (such as "YellowTheme") appear immediately without restarting Prelude.
    ''' </summary>
    Private Sub OnThemeDropDownOpened(sender As Object, e As EventArgs) Handles app_theme_selector.DropDownOpened
        If isLoadingApplicationOptions OrElse Not ThemeManager.HasCustomThemesFileChanged() Then Return
        availableThemes = ThemeManager.LoadThemes(forceReload:=True)
        LogThemeLoadProblemsIfChanged()

        ' If the active theme came from app_themes.json (or was removed), re-apply straight away.
        If activeTheme.IsFromCustomFile OrElse
           String.Equals(activeTheme.Name, ThemeManager.CustomThemeName, StringComparison.OrdinalIgnoreCase) Then
            ApplyThemeFromSettings()
        End If
        ShowThemeChoices()
    End Sub

    ''' <summary>
    ''' Switches theme straight away. Selecting "Custom" when app_themes.json doesn't exist yet asks
    ''' permission to create the commented template file first.
    ''' </summary>
    Private Sub OnThemeChanged(sender As Object, e As SelectionChangedEventArgs) Handles app_theme_selector.SelectionChanged
        If isLoadingApplicationOptions OrElse app_theme_selector.SelectedItem Is Nothing Then Return
        Dim selectedName = CStr(app_theme_selector.SelectedItem)

        ' First-time "Custom" selection: offer to create app_themes.json in Prelude's folder.
        If String.Equals(selectedName, ThemeManager.CustomThemeName, StringComparison.OrdinalIgnoreCase) AndAlso
           Not ThemeManager.CustomThemesFileExists() Then
            Dim explanation = "Prelude will create 'app_themes.json' in the application folder:" & Environment.NewLine &
                              AppPaths.CustomThemesFile & Environment.NewLine & Environment.NewLine &
                              "You can edit that file to customise the 'Custom' theme's colours or add extra themes of your own " &
                              "(for example, 'YellowTheme'). Any themes you add will appear in this Theme menu automatically." & Environment.NewLine & Environment.NewLine &
                              "Create app_themes.json now?"
            Dim createFile = MessageDialog.ShowMessage(Me, "Create custom themes file?", explanation, "Yes", "No")
            If Not createFile Then
                ShowThemeChoices()
                Return
            End If

            Try
                ThemeManager.CreateCustomThemesTemplateFile()
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                       TypeOf ex Is SecurityException
                MessageDialog.ShowMessage(Me, "Couldn't create app_themes.json",
                    "Prelude couldn't create " & AppPaths.CustomThemesFile & Environment.NewLine & ex.Message)
                ShowThemeChoices()
                Return
            End Try

            currentAppSettings.ThemeName = ThemeManager.CustomThemeName
            SaveAppSettings()
            ApplyThemeFromSettings(forceReload:=True)
            ShowThemeChoices()
            app_settings_status_text.Text = "Created app_themes.json in Prelude's folder. Edit it to customise colours or add extra themes."
            Return
        End If

        ' Reload app_themes.json when selecting Custom (or if the file changed on disk), so edits and new themes apply immediately.
        Dim shouldReload = String.Equals(selectedName, ThemeManager.CustomThemeName, StringComparison.OrdinalIgnoreCase) OrElse
                           ThemeManager.HasCustomThemesFileChanged()
        currentAppSettings.ThemeName = selectedName
        SaveAppSettings()
        ApplyThemeFromSettings(forceReload:=shouldReload)
        ShowThemeChoices()

        If ThemeManager.LastLoadProblems.Count > 0 AndAlso
           (activeTheme.IsFromCustomFile OrElse String.Equals(selectedName, ThemeManager.CustomThemeName, StringComparison.OrdinalIgnoreCase)) Then
            app_settings_status_text.Text = "Theme: " & activeTheme.Name & " (app_themes.json had a warning - see Server Log)."
        Else
            app_settings_status_text.Text = "Theme: " & activeTheme.Name & "."
        End If
    End Sub

    Private Sub OnUiScaleChanged(sender As Object, e As SelectionChangedEventArgs) Handles app_ui_scale_selector.SelectionChanged
        If isLoadingApplicationOptions OrElse app_ui_scale_selector.SelectedValue Is Nothing Then Return
        currentAppSettings.UiScalePercent = Integer.Parse(CStr(app_ui_scale_selector.SelectedValue), Globalization.CultureInfo.InvariantCulture)
        SaveAppSettings()
        ChangeUiScale()
    End Sub

#End Region

#Region "Model list"

    Private Sub OnCleanNamesClick(sender As Object, e As RoutedEventArgs) Handles app_clean_names_switch.Click
        currentAppSettings.UseCleanModelNames = app_clean_names_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
        ShowModelList()
    End Sub

    Private Sub OnShowSizesClick(sender As Object, e As RoutedEventArgs) Handles app_show_sizes_switch.Click
        currentAppSettings.ShowModelSizes = app_show_sizes_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
        ShowModelList()
    End Sub

    Private Sub OnModelSortChanged(sender As Object, e As SelectionChangedEventArgs) Handles app_model_sort_selector.SelectionChanged
        If isLoadingApplicationOptions OrElse app_model_sort_selector.SelectedValue Is Nothing Then Return
        currentAppSettings.ModelSortOrder = CStr(app_model_sort_selector.SelectedValue)
        SaveAppSettings()
        ShowModelList()
    End Sub

#End Region

#Region "Updates, logs & settings files"

    Private Sub OnUpdateCheckChanged(sender As Object, e As SelectionChangedEventArgs) Handles app_update_check_selector.SelectionChanged
        If isLoadingApplicationOptions OrElse app_update_check_selector.SelectedValue Is Nothing Then Return
        currentAppSettings.UpdateCheckFrequency = CStr(app_update_check_selector.SelectedValue)
        SaveAppSettings()
    End Sub

    Private Sub OnLogToFileClick(sender As Object, e As RoutedEventArgs) Handles app_log_to_file_switch.Click
        currentAppSettings.SaveServerLogToFile = app_log_to_file_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
        ' Turning it off closes the file now (so it can be moved / deleted).
        If Not currentAppSettings.SaveServerLogToFile Then CloseServerLogFile()
    End Sub

    ''' <summary>Closes logs\llama-server.log if it is open.</summary>
    Private Sub CloseServerLogFile()
        If serverLogFile Is Nothing Then Return
        serverLogFile.Dispose()
        serverLogFile = Nothing
    End Sub

    Private Sub OnJumpToServerLogClick(sender As Object, e As RoutedEventArgs) Handles app_jump_to_server_log.Click
        ScrollToServerLog()
    End Sub

    Private Sub OnOpenPreludeFolderClick(sender As Object, e As RoutedEventArgs) Handles app_open_prelude_folder.Click
        OpenFolderInExplorer(AppPaths.ApplicationFolder)
    End Sub

    ''' <summary>Saves the settings (without passwords / keys / window position) to a file of the user's choice.</summary>
    Private Sub OnExportSettingsClick(sender As Object, e As RoutedEventArgs) Handles app_export_settings.Click
        Dim saveDialog As New Microsoft.Win32.SaveFileDialog With {
            .Title = "Export Prelude settings",
            .Filter = SettingsFileFilter,
            .FileName = DefaultExportFileName
        }
        ' ShowDialog returns True only when the user pressed Save.
        If Not saveDialog.ShowDialog(Me).GetValueOrDefault(False) Then Return

        Try
            JsonFile.Save(saveDialog.FileName, currentAppSettings.CreateExportCopy())
            app_settings_status_text.Text = "Settings exported to " & saveDialog.FileName & " (passwords and API keys are not included)."
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            MessageDialog.ShowMessage(Me, "Export failed", ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Replaces the settings with ones from an exported file. This PC's passwords / keys and window
    ''' position are kept, and folders that don't exist on this PC are ignored.
    ''' </summary>
    Private Async Sub OnImportSettingsClick(sender As Object, e As RoutedEventArgs) Handles app_import_settings.Click
        If IsServerActive Then
            MessageDialog.ShowMessage(Me, "Model is running", "Stop the running model before importing settings.")
            Return
        End If

        Dim openDialog As New Microsoft.Win32.OpenFileDialog With {
            .Title = "Import Prelude settings",
            .Filter = SettingsFileFilter
        }
        ' ShowDialog returns True only when the user pressed Open.
        If Not openDialog.ShowDialog(Me).GetValueOrDefault(False) Then Return

        Dim imported As AppSettings
        Try
            Dim rawJson = File.ReadAllText(openDialog.FileName)
            Dim validationProblem As String = Nothing
            If Not AppSettings.IsValidSettingsJson(rawJson, validationProblem) Then
                MessageDialog.ShowMessage(Me, "Import failed", validationProblem)
                Return
            End If
            imported = JsonFile.Parse(Of AppSettings)(rawJson)
        Catch ex As Exception
            MessageDialog.ShowMessage(Me, "Import failed", "That file couldn't be read as Prelude settings." & Environment.NewLine & ex.Message)
            Return
        End Try

        Dim confirmed = MessageDialog.ShowMessage(Me, "Import settings?",
            "Your current settings will be replaced by the ones in this file. Passwords, API keys and the window position on this PC are kept.",
            "Import", "Cancel")
        If Not confirmed Then Return

        ' Keep what belongs to this PC / Windows account.
        imported.Kind = Nothing
        imported.BraveApiKey = currentAppSettings.BraveApiKey
        imported.BroadcastPassword = currentAppSettings.BroadcastPassword
        imported.HasSavedWindowPosition = currentAppSettings.HasSavedWindowPosition
        imported.WindowLeft = currentAppSettings.WindowLeft
        imported.WindowTop = currentAppSettings.WindowTop
        imported.WindowWidth = currentAppSettings.WindowWidth
        imported.WindowLayoutVersion = currentAppSettings.WindowLayoutVersion
        imported.LastSectionName = currentAppSettings.LastSectionName
        If String.IsNullOrEmpty(imported.LastModelPath) OrElse Not File.Exists(imported.LastModelPath) Then
            imported.LastModelPath = currentAppSettings.LastModelPath
        End If
        If imported.RecentModelPaths Is Nothing OrElse imported.RecentModelPaths.Count = 0 Then
            imported.RecentModelPaths = currentAppSettings.RecentModelPaths
        Else
            imported.RecentModelPaths = imported.RecentModelPaths.Where(Function(recentPath) Not String.IsNullOrEmpty(recentPath) AndAlso File.Exists(recentPath)).ToList()
        End If
        If imported.IsUsingCustomLlamaFolder AndAlso Not Directory.Exists(imported.CustomLlamaFolder) Then
            imported.CustomLlamaFolder = currentAppSettings.CustomLlamaFolder
        End If
        If imported.IsUsingCustomModelsFolder AndAlso Not Directory.Exists(imported.CustomModelsFolder) Then
            imported.CustomModelsFolder = currentAppSettings.CustomModelsFolder
        End If

        currentAppSettings = imported
        SaveAppSettings()
        Await ReloadAllSettingsIntoUiAsync()
        app_settings_status_text.Text = "Settings imported from " & openDialog.FileName & "."
    End Sub

    ''' <summary>Puts every Application option back to its default (other pages are not affected).</summary>
    Private Sub OnResetOptionsClick(sender As Object, e As RoutedEventArgs) Handles app_reset_options.Click
        Dim confirmed = MessageDialog.ShowMessage(Me, "Reset these options?",
            "Every option on this Application page goes back to its default (Start with Windows is switched off). " &
            "Folders, Web Access, Broadcast and the model settings are not changed.",
            "Reset", "Cancel")
        If Not confirmed Then Return

        currentAppSettings.ResetApplicationOptions()
        Try
            StartupRegistration.Disable()
        Catch ex As Exception When IsRegistryProblem(ex)
            Debug.WriteLine("Could not remove the start-up entry: " & ex.Message)
        End Try
        SaveAppSettings()
        ApplyAllApplicationOptions()
        app_settings_status_text.Text = "Application options reset to their defaults."
    End Sub

    ''' <summary>After an import: refreshes every page and re-applies everything from currentAppSettings.</summary>
    Private Async Function ReloadAllSettingsIntoUiAsync() As Task
        InitialiseEngineSection()
        InitialiseWebAccess()
        InitialiseBroadcast()
        ApplyAllApplicationOptions()
        Await RefreshModelListAsync()
    End Function

    ''' <summary>Shows and applies every Application option (after a reset or an import).</summary>
    Private Sub ApplyAllApplicationOptions()
        ApplyThemeFromSettings()
        ApplyLogoVisibility(adjustWindowWidth:=True)
        LoadApplicationOptions()
        ChangeUiScale()
        ShowModelList()
        UpdateTrayIconVisibility()
        ApplyServerPriority()
        UpdateSleepPrevention()
        UpdateIdleCheckTimer()
        If Not currentAppSettings.SaveServerLogToFile Then CloseServerLogFile()
    End Sub

#End Region

#Region "Helpers"

    ''' <summary>Reads the Start with Windows state from the registry (False if it can't be read).</summary>
    Private Shared Function IsStartWithWindowsOn() As Boolean
        Try
            Return StartupRegistration.IsEnabled()
        Catch ex As Exception When IsRegistryProblem(ex)
            Return False
        End Try
    End Function

    ''' <summary>The errors the registry can raise when access is refused or it can't be written.</summary>
    Private Shared Function IsRegistryProblem(ex As Exception) As Boolean
        Return TypeOf ex Is SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
    End Function

#End Region

End Class
