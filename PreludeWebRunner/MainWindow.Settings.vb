' =====================================================================
'  MainWindow.Settings.vb   (part of the MainWindow class)
'  ---------------------------------------------------------------------
'  The settings pages and the Model Presets page.
'
'  All setting controls are data-bound to "currentLaunchSettings" (see the
'  {Binding ...} entries in MainWindow.xaml), so there is no per-control
'  code here - only presets, profiles, reset, and keeping the bindings fresh.
'
'  The "Model family or profile" dropdown lists (PresetChoice entries):
'    1. Custom   - whatever is on the pages right now; change anything,
'                  come back and save it as a profile.
'    2. The user's own profiles (every setting, system prompt and
'       hardware included), kept in model-profiles.json - "Load profile"
'       copies them in.
'    3. The model families: Prelude's built-in ones plus any from a
'       model-defaults.json next to the .exe - "Apply preset" copies in
'       their Chat or Coding sampling values only.
' =====================================================================

Imports System.IO
Imports System.Windows.Input

Partial Class MainWindow

#Region "Settings state"

    ''' <summary>The current Advanced Settings values (what Run will use).</summary>
    Private ReadOnly currentLaunchSettings As New LaunchSettings()

    ''' <summary>Model families: the built-in ones, plus any from the user's own model-defaults.json (see ModelDefaultsFile.LoadFamilies).</summary>
    Private modelFamilies As New List(Of ModelFamilyPreset)()

    ''' <summary>The user's saved model profiles (from model-profiles.json - see ModelProfileStore).</summary>
    Private modelProfiles As New List(Of ModelProfile)()

    ''' <summary>Everything in the "Model family or profile" dropdown, in order.</summary>
    Private presetChoices As New List(Of PresetChoice)()

    ''' <summary>Name of the last profile loaded automatically when picking a model (empty once settings are reset or replaced by hand).</summary>
    Private lastAutoLoadedProfileName As String = String.Empty

    ''' <summary>File dialogs for export / import: profile files are .json.</summary>
    Private Const ProfileFileFilter As String = "Prelude model profile (*.json)|*.json|All files (*.*)|*.*"

    ''' <summary>Button text for the two things the main button on the page can do.</summary>
    Private Const ApplyPresetButtonText As String = "Apply preset"
    Private Const LoadProfileButtonText As String = "Load profile"

#End Region

    ''' <summary>Connects the pages to the settings and loads presets and profiles. Called once on load.</summary>
    Private Sub InitialiseSettingsPages()
        settings_pages.DataContext = currentLaunchSettings
        LoadPresetChoices(PresetChoiceKind.Custom, Nothing)
        UpdateAutoUseDescription()
        RefreshVisionFileChoices()
    End Sub

#Region "Dropdown contents"

    ''' <summary>
    ''' (Re)fills the dropdown: Custom, the user's profiles, then the built-in families. Afterwards
    ''' selects the profile with the given name (after a save or import), or the given kind's first entry.
    ''' </summary>
    Private Sub LoadPresetChoices(selectKind As PresetChoiceKind, selectProfileName As String)
        Dim familyLoadError As String = Nothing
        modelFamilies = ModelDefaultsFile.LoadFamilies(familyLoadError)
        Dim profileLoadProblems As String = Nothing
        modelProfiles = ModelProfileStore.LoadAll(profileLoadProblems)

        presetChoices = New List(Of PresetChoice) From {PresetChoice.ForCustom()}
        presetChoices.AddRange(modelProfiles.Select(Function(profile) PresetChoice.ForProfile(profile)))
        presetChoices.AddRange(modelFamilies.Select(Function(family) PresetChoice.ForFamily(family)))
        preset_family_selector.ItemsSource = presetChoices

        Dim choiceToSelect As PresetChoice = Nothing
        If Not String.IsNullOrEmpty(selectProfileName) Then choiceToSelect = FindProfileChoice(selectProfileName)
        If choiceToSelect Is Nothing Then choiceToSelect = presetChoices.FirstOrDefault(Function(choice) choice.Kind = selectKind)
        If choiceToSelect Is Nothing Then choiceToSelect = presetChoices.First()
        preset_family_selector.SelectedItem = choiceToSelect

        ' Problems with either file source are shown, but never stop the page working.
        preset_status_text.Text = String.Join(" ", {familyLoadError, profileLoadProblems}.Where(Function(problem) Not String.IsNullOrEmpty(problem)))
        UpdatePresetPreview()
    End Sub

    ''' <summary>The dropdown entry of the profile with this name (Nothing if there isn't one).</summary>
    Private Function FindProfileChoice(profileName As String) As PresetChoice
        Return presetChoices.FirstOrDefault(Function(choice) choice.Kind = PresetChoiceKind.Profile AndAlso
                                                                String.Equals(choice.Profile.Name, profileName, StringComparison.CurrentCultureIgnoreCase))
    End Function

    ''' <summary>The selected dropdown entry (Nothing only while the window is being built).</summary>
    Private Function GetSelectedPresetChoice() As PresetChoice
        Return TryCast(preset_family_selector.SelectedItem, PresetChoice)
    End Function

    ''' <summary>The selected profile, or Nothing if Custom or a family is selected.</summary>
    Private Function GetSelectedProfile() As ModelProfile
        Dim choice = GetSelectedPresetChoice()
        Return If(choice IsNot Nothing AndAlso choice.Kind = PresetChoiceKind.Profile, choice.Profile, Nothing)
    End Function

#End Region

#Region "Following the selected model"

    ''' <summary>
    ''' Called when a model is picked in the main dropdown. If one of the user's profiles is set to
    ''' "use automatically" for this model it is selected and loaded; otherwise the matching
    ''' built-in family (if any) is selected, ready to apply, as before.
    ''' </summary>
    Private Sub SelectPresetFamilyForModel(model As ModelEntry)
        UpdateAutoUseDescription()
        Dim modelFileName = GetSelectedModelFileName()
        If modelFileName Is Nothing Then Return

        Dim automaticProfile = modelProfiles.FirstOrDefault(Function(profile) profile.IsAutoUsedFor(modelFileName))
        If automaticProfile IsNot Nothing Then
            preset_family_selector.SelectedItem = FindProfileChoice(automaticProfile.Name)
            LoadProfileIntoSettings(automaticProfile)
            lastAutoLoadedProfileName = automaticProfile.Name
            preset_status_text.Text = "Loaded your profile """ & automaticProfile.Name & """ automatically for " & modelFileName & "."
            Return
        End If

        Dim matchingFamily = presetChoices.FirstOrDefault(Function(choice) choice.Kind = PresetChoiceKind.Family AndAlso choice.Family.MatchesModelFile(modelFileName))
        If matchingFamily IsNot Nothing Then preset_family_selector.SelectedItem = matchingFamily

        If Not String.IsNullOrEmpty(lastAutoLoadedProfileName) Then
            preset_status_text.Text = If(matchingFamily IsNot Nothing,
                "Selected " & matchingFamily.Family.Name & " - press Apply preset to use its recommended values (settings from """ & lastAutoLoadedProfileName & """ are still active).",
                "Settings from """ & lastAutoLoadedProfileName & """ are still active - press Reset to return to llama.cpp defaults.")
        Else
            preset_status_text.Text = String.Empty
        End If
    End Sub

    ''' <summary>File name of the model picked in the main dropdown, or Nothing if no real model is picked.</summary>
    Private Function GetSelectedModelFileName() As String
        Dim model = TryCast(model_selector.SelectedItem, ModelEntry)
        If model Is Nothing OrElse model.IsPlaceholder Then Return Nothing
        Return Path.GetFileName(model.FullPath)
    End Function

    ''' <summary>Names the selected model in the "Use automatically" row (and notes if a profile is bound to another model).</summary>
    Private Sub UpdateAutoUseDescription()
        If profile_auto_use_row Is Nothing Then Return
        Dim modelFileName = GetSelectedModelFileName()
        Dim selectedProfile = GetSelectedProfile()
        profile_auto_use_switch.IsEnabled = modelFileName IsNot Nothing

        If modelFileName Is Nothing Then
            profile_auto_use_row.Description = If(selectedProfile IsNot Nothing AndAlso Not String.IsNullOrEmpty(selectedProfile.AutoUseForModelFile),
                "Currently set to load automatically for " & selectedProfile.AutoUseForModelFile & ".",
                "Pick a model in the dropdown first.")
        ElseIf selectedProfile IsNot Nothing AndAlso Not String.IsNullOrEmpty(selectedProfile.AutoUseForModelFile) AndAlso
               Not selectedProfile.IsAutoUsedFor(modelFileName) Then
            profile_auto_use_row.Description = "Currently loads automatically for " & selectedProfile.AutoUseForModelFile &
                                               ". Turn on to use it for " & modelFileName & " instead."
        Else
            profile_auto_use_row.Description = "Loads this profile by itself whenever " & modelFileName & " is picked in the model dropdown."
        End If
    End Sub

#End Region

#Region "Preview and the main button"

    ''' <summary>The Chat or Coding values of the selected family (Nothing if a family isn't selected).</summary>
    Private Function GetSelectedPresetValues() As PresetValues
        Dim choice = GetSelectedPresetChoice()
        If choice Is Nothing OrElse choice.Kind <> PresetChoiceKind.Family Then Return Nothing
        Return If(IsCodingPresetSelected(), choice.Family.Coding, choice.Family.Chat)
    End Function

    Private Function IsCodingPresetSelected() As Boolean
        Return preset_use_coding.IsChecked.GetValueOrDefault(False)
    End Function

    ''' <summary>Refreshes the preview box, the main button and the profile buttons for the selected entry.</summary>
    Private Sub UpdatePresetPreview()
        ' Guard: these controls fire events while the window is still being built.
        If preset_preview_text Is Nothing OrElse preset_family_selector Is Nothing OrElse save_profile Is Nothing Then Return

        Dim choice = GetSelectedPresetChoice()
        Dim kind = If(choice Is Nothing, PresetChoiceKind.Custom, choice.Kind)

        ' Chat / Coding only applies to built-in families.
        preset_use_row.Visibility = If(kind = PresetChoiceKind.Family, Visibility.Visible, Visibility.Collapsed)
        ' Custom is already what's on the pages, so there is nothing to apply.
        apply_preset.Visibility = If(kind = PresetChoiceKind.Custom, Visibility.Collapsed, Visibility.Visible)
        apply_preset.Content = If(kind = PresetChoiceKind.Profile, LoadProfileButtonText, ApplyPresetButtonText)
        ' Delete and Export work on a saved profile.
        delete_profile.IsEnabled = (kind = PresetChoiceKind.Profile)
        export_profile.IsEnabled = (kind = PresetChoiceKind.Profile)

        Select Case kind
            Case PresetChoiceKind.Custom
                preset_preview_header.Text = "Your current settings"
                preset_preview_text.Text = currentLaunchSettings.Describe()
                preset_notes_text.Text = "Change anything on the following pages, then come back here, give it a name below and press Save profile."
                preset_source_text.Text = String.Empty

            Case PresetChoiceKind.Profile
                Dim profile = choice.Profile
                preset_preview_header.Text = "What will be set (every setting)"
                preset_preview_text.Text = profile.Settings.Describe()
                preset_notes_text.Text = If(String.IsNullOrEmpty(profile.AutoUseForModelFile), "Loaded by hand only.",
                                            "Loads automatically for " & profile.AutoUseForModelFile & ".")
                preset_source_text.Text = If(String.IsNullOrEmpty(profile.SavedAt), String.Empty, "Saved " & profile.SavedAt)
                ' Ready to update it: its name and its "use automatically" state for the selected model.
                profile_name_text.Text = profile.Name
                profile_auto_use_switch.IsChecked = profile.IsAutoUsedFor(GetSelectedModelFileName())

            Case Else
                Dim values = GetSelectedPresetValues()
                preset_preview_header.Text = "What will be set"
                preset_preview_text.Text = If(values Is Nothing, "Choose a model family.", values.Describe())
                preset_notes_text.Text = If(choice.Family.Notes, String.Empty)
                preset_source_text.Text = If(String.IsNullOrEmpty(choice.Family.Source), String.Empty, "Source: " & choice.Family.Source)
        End Select

        UpdateAutoUseDescription()
    End Sub

    Private Sub OnPresetFamilyChanged(sender As Object, e As SelectionChangedEventArgs) Handles preset_family_selector.SelectionChanged
        UpdatePresetPreview()
    End Sub

    Private Sub OnPresetUseChanged(sender As Object, e As RoutedEventArgs) Handles preset_use_chat.Checked, preset_use_coding.Checked
        UpdatePresetPreview()
    End Sub

    ''' <summary>Coming back to the page after changing settings elsewhere: refresh the "Your current settings" summary.</summary>
    Private Sub OnPresetsPageVisibilityChanged(sender As Object, e As DependencyPropertyChangedEventArgs) Handles page_presets.IsVisibleChanged
        If page_presets.IsVisible Then UpdatePresetPreview()
    End Sub

    ''' <summary>"Apply preset" (built-in family) or "Load profile" (the user's profile).</summary>
    Private Sub OnApplyPresetClick(sender As Object, e As RoutedEventArgs) Handles apply_preset.Click
        Dim choice = GetSelectedPresetChoice()
        If choice Is Nothing Then Return

        Select Case choice.Kind
            Case PresetChoiceKind.Profile
                lastAutoLoadedProfileName = String.Empty
                LoadProfileIntoSettings(choice.Profile)
                preset_status_text.Text = "Loaded your profile """ & choice.Profile.Name & """ - every setting, including the system prompt and hardware."

            Case PresetChoiceKind.Family
                Dim values = GetSelectedPresetValues()
                If values Is Nothing Then Return
                lastAutoLoadedProfileName = String.Empty
                currentLaunchSettings.ApplyPreset(values)
                RefreshSettingsBindings()
                preset_status_text.Text = "Applied " & choice.Family.Name & " - " & If(IsCodingPresetSelected(), "Coding", "Chat") &
                                          ". Work down the sections on the left to adjust anything else."
        End Select
    End Sub

    ''' <summary>Replaces every setting with the profile's and refreshes all the pages.</summary>
    Private Sub LoadProfileIntoSettings(profile As ModelProfile)
        currentLaunchSettings.CopyFrom(profile.Settings)
        RefreshSettingsBindings()
        UpdatePresetPreview()
    End Sub

    ''' <summary>Clears every setting back to llama.cpp's own defaults (after confirming).</summary>
    Private Sub OnResetAllSettingsClick(sender As Object, e As RoutedEventArgs) Handles reset_all_settings.Click
        Dim confirmed = MessageDialog.ShowMessage(Me, "Reset all settings?",
                                                  "Every Advanced Setting (including the system prompt) will be cleared so llama.cpp uses its own defaults. Your saved profiles are not changed.",
                                                  "Reset", "Cancel")
        If Not confirmed Then Return

        lastAutoLoadedProfileName = String.Empty
        currentLaunchSettings.ResetToLlamaDefaults()
        RefreshSettingsBindings()
        UpdatePresetPreview()
        preset_status_text.Text = "All settings reset to llama.cpp defaults."
    End Sub

#End Region

#Region "Saving, deleting, exporting and importing profiles"

    ''' <summary>
    ''' Saves every current setting under the typed name. An existing profile with that name is
    ''' updated (after confirming, unless it is the one selected); any other name makes a new one.
    ''' </summary>
    Private Sub OnSaveProfileClick(sender As Object, e As RoutedEventArgs) Handles save_profile.Click
        CommitPendingSettingEdits()
        Dim profileName = ModelProfile.CleanName(profile_name_text.Text)
        If profileName.Length = 0 Then
            profile_status_text.Text = "Type a name for the profile first."
            profile_name_text.Focus()
            Return
        End If

        Dim existingProfile = modelProfiles.FirstOrDefault(Function(profile) String.Equals(profile.Name, profileName, StringComparison.CurrentCultureIgnoreCase))
        If existingProfile IsNot Nothing AndAlso existingProfile IsNot GetSelectedProfile() Then
            Dim replaceConfirmed = MessageDialog.ShowMessage(Me, "Replace profile?",
                "You already have a profile called """ & existingProfile.Name & """. Replace it with your current settings?", "Replace", "Cancel")
            If Not replaceConfirmed Then Return
        End If

        ' Build a fresh object (reusing StoreId when updating) so a failed disk write never leaves half-changed state in memory.
        Dim selectedModelFile = GetSelectedModelFileName()
        Dim autoUseModelFile As String
        If profile_auto_use_switch.IsChecked.GetValueOrDefault(False) AndAlso selectedModelFile IsNot Nothing Then
            autoUseModelFile = selectedModelFile
        ElseIf existingProfile IsNot Nothing AndAlso Not String.IsNullOrEmpty(existingProfile.AutoUseForModelFile) AndAlso
               (selectedModelFile Is Nothing OrElse Not existingProfile.IsAutoUsedFor(selectedModelFile)) Then
            ' The switch was off only because a different model (or none) is currently selected: keep its existing binding.
            autoUseModelFile = existingProfile.AutoUseForModelFile
        Else
            autoUseModelFile = Nothing
        End If

        Dim profileToSave As New ModelProfile With {
            .StoreId = If(existingProfile IsNot Nothing, existingProfile.StoreId, Guid.NewGuid().ToString()),
            .Name = profileName,
            .Settings = currentLaunchSettings.CreateCopy(),
            .AutoUseForModelFile = autoUseModelFile
        }

        Try
            Dim takenOverName As String = Nothing
            ModelProfileStore.Save(profileToSave, takenOverName)
            LoadPresetChoices(PresetChoiceKind.Profile, profileName)
            profile_status_text.Text = "Saved """ & profileName & """." &
                If(autoUseModelFile Is Nothing, String.Empty, " It will load automatically for " & autoUseModelFile & ".") &
                If(takenOverName Is Nothing, String.Empty, " (""" & takenOverName & """ no longer does.)") &
                WithLeadingSpace(ModelProfileStore.TakeSaveNote())
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            MessageDialog.ShowMessage(Me, "Couldn't save the profile", ex.Message)
        End Try
    End Sub

    ''' <summary>Deletes the selected profile (after confirming). The current settings are not changed.</summary>
    Private Sub OnDeleteProfileClick(sender As Object, e As RoutedEventArgs) Handles delete_profile.Click
        Dim profile = GetSelectedProfile()
        If profile Is Nothing Then Return
        Dim confirmed = MessageDialog.ShowMessage(Me, "Delete profile?",
            "Delete your profile """ & profile.Name & """? Your current settings stay as they are.", "Delete", "Cancel")
        If Not confirmed Then Return

        Try
            ModelProfileStore.Delete(profile)
            LoadPresetChoices(PresetChoiceKind.Custom, Nothing)
            profile_status_text.Text = "Deleted """ & profile.Name & """." & WithLeadingSpace(ModelProfileStore.TakeSaveNote())
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            MessageDialog.ShowMessage(Me, "Couldn't delete the profile", ex.Message)
        End Try
    End Sub

    ''' <summary>Saves a copy of the selected profile to a file of the user's choice.</summary>
    Private Sub OnExportProfileClick(sender As Object, e As RoutedEventArgs) Handles export_profile.Click
        Dim profile = GetSelectedProfile()
        If profile Is Nothing Then Return

        Dim saveDialog As New Microsoft.Win32.SaveFileDialog With {
            .Title = "Export model profile",
            .Filter = ProfileFileFilter,
            .FileName = ModelProfile.MakeFileName(profile.Name)
        }
        ' ShowDialog returns True only when the user pressed Save.
        If Not saveDialog.ShowDialog(Me).GetValueOrDefault(False) Then Return

        Try
            ModelProfileStore.Export(profile, saveDialog.FileName)
            profile_status_text.Text = "Exported """ & profile.Name & """ to " & saveDialog.FileName & "."
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            MessageDialog.ShowMessage(Me, "Export failed", ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Adds a profile from an exported file to the list (it isn't loaded until "Load profile").
    ''' If the name is taken, the user chooses to replace that profile or keep both.
    ''' </summary>
    Private Sub OnImportProfileClick(sender As Object, e As RoutedEventArgs) Handles import_profile.Click
        Dim openDialog As New Microsoft.Win32.OpenFileDialog With {
            .Title = "Import model profile",
            .Filter = ProfileFileFilter
        }
        ' ShowDialog returns True only when the user pressed Open.
        If Not openDialog.ShowDialog(Me).GetValueOrDefault(False) Then Return

        Dim imported = ModelProfileStore.TryReadFile(openDialog.FileName)
        If imported Is Nothing Then
            MessageDialog.ShowMessage(Me, "Import failed", "That file isn't a Prelude model profile (or it is damaged).")
            Return
        End If
        Dim sameNameProfile = modelProfiles.FirstOrDefault(Function(profile) String.Equals(profile.Name, imported.Name, StringComparison.CurrentCultureIgnoreCase))
        If sameNameProfile IsNot Nothing Then
            Dim conflictChoice = MessageDialog.ShowChoice(Me, "Profile name already used",
                "You already have a profile called """ & sameNameProfile.Name & """. Replace it, or keep both (the imported one gets a number added)?",
                "Replace", "Keep both", "Cancel")
            If conflictChoice = MessageDialogResult.Cancelled Then Return
            If conflictChoice = MessageDialogResult.Primary Then
                ' Taking the existing profile's StoreId makes saving replace it.
                imported.StoreId = sameNameProfile.StoreId
            Else
                imported.Name = ModelProfileStore.GetFreeName(imported.Name, modelProfiles)
            End If
        End If

        Try
            ' A profile already set to load automatically for the same model keeps that job.
            Dim droppedModelFile = imported.AutoUseForModelFile
            Dim autoUseDropped = Not String.IsNullOrEmpty(droppedModelFile) AndAlso
                                 modelProfiles.Any(Function(profile) profile.StoreId <> imported.StoreId AndAlso profile.IsAutoUsedFor(droppedModelFile))
            If autoUseDropped Then imported.AutoUseForModelFile = Nothing

            ModelProfileStore.Save(imported)
            LoadPresetChoices(PresetChoiceKind.Profile, imported.Name)
            profile_status_text.Text = "Imported """ & imported.Name & """. Press Load profile to use it." &
                If(autoUseDropped, " (Another profile already loads automatically for " & droppedModelFile & ", so this one won't.)", String.Empty) &
                WithLeadingSpace(ModelProfileStore.TakeSaveNote())
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            MessageDialog.ShowMessage(Me, "Import failed", ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Shows model-profiles.json (every saved profile) selected in File Explorer. Before the first
    ''' profile is saved there is no such file yet, so the user is told that instead.
    ''' </summary>
    Private Sub OnShowProfilesFileClick(sender As Object, e As RoutedEventArgs) Handles show_profiles_file.Click
        If Not File.Exists(AppPaths.ModelProfilesFile) Then
            profile_status_text.Text = "No profiles saved yet - model-profiles.json is made next to Prelude when you save your first one."
            Return
        End If

        ' "/select," opens the folder with the file highlighted.
        Const ExplorerSelectSwitch As String = "/select,"
        Try
            Using startedProcess = Process.Start(New ProcessStartInfo("explorer.exe", ExplorerSelectSwitch & ServerArgumentsBuilder.QuoteArgument(AppPaths.ModelProfilesFile)) With {.UseShellExecute = True})
            End Using
        Catch ex As System.ComponentModel.Win32Exception
            MessageDialog.ShowMessage(Me, "Couldn't open File Explorer", AppPaths.ModelProfilesFile & Environment.NewLine & ex.Message)
        End Try
    End Sub

    ''' <summary>The text with a space in front (to add a sentence to a status line), or empty if there is no text.</summary>
    Private Shared Function WithLeadingSpace(sentence As String) As String
        Return If(String.IsNullOrEmpty(sentence), String.Empty, " " & sentence)
    End Function

#End Region

#Region "Vision file (Hardware & performance page)"

    ''' <summary>One entry of the "Vision file" dropdown: Automatic ("" file name) or one mmproj file.</summary>
    Private NotInheritable Class VisionFileChoice
        ''' <summary>File name stored in LaunchSettings.VisionProjectorFile; "" = Automatic.</summary>
        Public Property FileName As String
        ''' <summary>Text shown in the dropdown.</summary>
        Public Property Text As String
        Public Overrides Function ToString() As String
            Return Text
        End Function
    End Class

    ''' <summary>Text of the first entry, which lets Prelude pick (see ModelCatalog.ChooseVisionProjector).</summary>
    Private Const AutomaticVisionFileText As String = "Automatic"
    ''' <summary>Only entry when the selected model has no vision file next to it.</summary>
    Private Const NoVisionFileText As String = "None next to this model"

    ''' <summary>True while the dropdown is being filled from code, so its SelectionChanged doesn't count as a user choice.</summary>
    Private isFillingVisionFileChoices As Boolean

    ''' <summary>
    ''' Fills the "Vision file" dropdown with the vision files next to the selected model and selects
    ''' the one in the settings (or Automatic). Called when the model changes and after the settings
    ''' are replaced (profile, preset, reset).
    ''' </summary>
    Private Sub RefreshVisionFileChoices()
        If vision_file_selector Is Nothing Then Return
        Dim model = TryCast(model_selector.SelectedItem, ModelEntry)
        Dim hasVisionFiles = model IsNot Nothing AndAlso Not model.IsPlaceholder AndAlso model.HasVisionProjector

        Dim choices As New List(Of VisionFileChoice)()
        If hasVisionFiles Then
            choices.Add(New VisionFileChoice With {.FileName = String.Empty, .Text = AutomaticVisionFileText})
            choices.AddRange(model.VisionProjectorPaths.Select(Function(projectorPath) New VisionFileChoice With {
                .FileName = Path.GetFileName(projectorPath), .Text = Path.GetFileName(projectorPath)}))
        Else
            choices.Add(New VisionFileChoice With {.FileName = String.Empty, .Text = NoVisionFileText})
        End If

        isFillingVisionFileChoices = True
        Try
            vision_file_selector.ItemsSource = choices
            ' The saved choice if it is next to this model; otherwise Automatic (the saved choice is kept,
            ' so a profile made for another model still works there).
            Dim savedChoice = choices.FirstOrDefault(Function(choice) choice.FileName.Length > 0 AndAlso
                                                                     String.Equals(choice.FileName, currentLaunchSettings.VisionProjectorFile, StringComparison.OrdinalIgnoreCase))
            vision_file_selector.SelectedItem = If(savedChoice, choices(0))
        Finally
            isFillingVisionFileChoices = False
        End Try

        UpdateVisionFileDescription()
    End Sub

    ''' <summary>Enables the dropdown only when it matters, and says which file Run will actually load.</summary>
    Private Sub UpdateVisionFileDescription()
        If vision_file_row Is Nothing Then Return
        Dim model = TryCast(model_selector.SelectedItem, ModelEntry)
        Dim hasVisionFiles = model IsNot Nothing AndAlso Not model.IsPlaceholder AndAlso model.HasVisionProjector
        Dim visionSwitchedOn = load_vision_switch.IsChecked.GetValueOrDefault(False)
        vision_file_selector.IsEnabled = hasVisionFiles AndAlso visionSwitchedOn

        If Not hasVisionFiles Then
            vision_file_row.Description = "No 'mmproj' file in the same folder as this model, so it runs text only."
        ElseIf Not visionSwitchedOn Then
            vision_file_row.Description = "Load vision projector is off, so the model runs text only."
        Else
            Dim fileToLoad = Path.GetFileName(ModelCatalog.ChooseVisionProjector(model, currentLaunchSettings.VisionProjectorFile))
            vision_file_row.Description = "Will load " & fileToLoad & "." &
                If(model.VisionProjectorPaths.Count > 1, " Automatic picks the one whose name best matches the model.", String.Empty)
        End If
    End Sub

    ''' <summary>The user picked a vision file (or Automatic): remember it in the settings.</summary>
    Private Sub OnVisionFileChanged(sender As Object, e As SelectionChangedEventArgs) Handles vision_file_selector.SelectionChanged
        If isFillingVisionFileChoices Then Return
        Dim choice = TryCast(vision_file_selector.SelectedItem, VisionFileChoice)
        If choice Is Nothing Then Return
        currentLaunchSettings.VisionProjectorFile = choice.FileName
        UpdateVisionFileDescription()
    End Sub

    ''' <summary>Load vision projector switched on or off: update the row below it.</summary>
    Private Sub OnLoadVisionSwitchChanged(sender As Object, e As RoutedEventArgs) Handles load_vision_switch.Checked, load_vision_switch.Unchecked
        UpdateVisionFileDescription()
    End Sub

#End Region

#Region "Helpers"

    ''' <summary>
    ''' Makes every bound control re-read currentLaunchSettings (after a preset or reset changed values
    ''' from code). Re-assigning the DataContext refreshes all bindings in one go. The vision file
    ''' dropdown is filled from code, so it is refreshed here too.
    ''' </summary>
    Private Sub RefreshSettingsBindings()
        settings_pages.DataContext = Nothing
        settings_pages.DataContext = currentLaunchSettings
        RefreshVisionFileChoices()
    End Sub

    ''' <summary>
    ''' Finishes any edit in progress (e.g. a number box still focused) so its value is tidied
    ''' and stored before the settings are used.
    ''' </summary>
    Private Sub CommitPendingSettingEdits()
        Keyboard.ClearFocus()
    End Sub

#End Region

End Class
