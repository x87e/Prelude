' =====================================================================
'  MainWindow.WebAccess.vb   (part of the MainWindow class)
'  ---------------------------------------------------------------------
'  The Web Access toggle (globe button in the toolbar, and the switch on
'  the Web Access settings page - both always show the same state) and
'  the Web Access options.
'
'  Turning it on/off only changes how llama-server is started next time
'  (see ServerArgumentsBuilder / McpWebServer), so if a model is already
'  running the user is offered a restart.
'
'  The options (provider, key, limits) are saved to app_config.json
'  straight away. The tool server re-reads that file each time llama-server
'  starts it, so option changes apply from the next search without a restart.
' =====================================================================

Imports System.Threading
Imports System.Windows.Input

Partial Class MainWindow

#Region "Web Access state"

    ''' <summary>True while the controls are being filled from settings, so their change events don't re-save.</summary>
    Private isLoadingWebAccessSettings As Boolean

    ''' <summary>Toolbar tooltip for each state.</summary>
    Private Const WebAccessOnToolTip As String = "Web access is on - the model can search the web. Click to turn it off."
    Private Const WebAccessOffToolTip As String = "Web access is off - click to let the model search the web"

#End Region

    ''' <summary>Fills the Web Access controls from app settings. Called once on load, after InitialiseEngineSection.</summary>
    Private Sub InitialiseWebAccess()
        isLoadingWebAccessSettings = True
        Try
            web_search_provider_selector.ItemsSource = WebSearchProviderOption.All
            web_search_provider_selector.SelectedItem = WebSearchProviderOption.FindById(currentAppSettings.WebSearchProvider)
            brave_api_key_text.Text = currentAppSettings.BraveApiKey
            searxng_url_text.Text = currentAppSettings.SearxngUrl
            web_max_results_box.Value = currentAppSettings.WebSearchMaxResults
            web_page_limit_box.Value = currentAppSettings.WebPageMaxCharacters
            web_allow_private_switch.IsChecked = currentAppSettings.WebAllowPrivateAddresses
            ShowWebAccessState()
        Finally
            isLoadingWebAccessSettings = False
        End Try
    End Sub

#Region "On / off"

    ''' <summary>Globe button in the toolbar.</summary>
    Private Async Sub OnWebAccessClick(sender As Object, e As RoutedEventArgs) Handles web_access.Click
        Await SetWebAccessEnabledAsync(web_access.IsChecked.GetValueOrDefault(False))
    End Sub

    ''' <summary>Switch on the Web Access page.</summary>
    Private Async Sub OnWebAccessSwitchClick(sender As Object, e As RoutedEventArgs) Handles web_access_switch.Click
        Await SetWebAccessEnabledAsync(web_access_switch.IsChecked.GetValueOrDefault(False))
    End Sub

    ''' <summary>Saves the new state, updates both controls, and offers to restart a running model.</summary>
    Private Async Function SetWebAccessEnabledAsync(enabled As Boolean) As Task
        currentAppSettings.WebAccessEnabled = enabled
        SaveAppSettings()
        ShowWebAccessState()

        ' Ask / restart automatically / leave it, as set under Application > "When a change needs a restart".
        Await OfferRestartAsync(If(enabled, "Turn web access on now?", "Turn web access off now?"),
            "The running model has to restart for this to take effect. Any chat in progress in the browser can carry on afterwards (refresh the page).")
    End Function

    ''' <summary>Makes the toolbar button and the page switch match the saved setting.</summary>
    Private Sub ShowWebAccessState()
        Dim enabled = currentAppSettings.WebAccessEnabled
        web_access.IsChecked = enabled
        web_access_switch.IsChecked = enabled
        web_access.ToolTip = If(enabled, WebAccessOnToolTip, WebAccessOffToolTip)
    End Sub

#End Region

#Region "Options (saved as soon as they change)"

    Private Sub OnWebSearchProviderChanged(sender As Object, e As SelectionChangedEventArgs) Handles web_search_provider_selector.SelectionChanged
        If isLoadingWebAccessSettings OrElse currentAppSettings Is Nothing Then Return
        Dim provider = TryCast(web_search_provider_selector.SelectedItem, WebSearchProviderOption)
        If provider Is Nothing Then Return
        currentAppSettings.WebSearchProvider = provider.Id
        SaveAppSettings()
    End Sub

    Private Sub OnBraveApiKeyLostFocus(sender As Object, e As KeyboardFocusChangedEventArgs) Handles brave_api_key_text.LostKeyboardFocus
        currentAppSettings.BraveApiKey = brave_api_key_text.Text.Trim()
        SaveAppSettings()
    End Sub

    Private Sub OnSearxngUrlLostFocus(sender As Object, e As KeyboardFocusChangedEventArgs) Handles searxng_url_text.LostKeyboardFocus
        currentAppSettings.SearxngUrl = searxng_url_text.Text.Trim()
        SaveAppSettings()
    End Sub

    ''' <summary>Empty box = put the saved value back.</summary>
    Private Sub OnWebMaxResultsCommitted(sender As Object, e As EventArgs) Handles web_max_results_box.ValueCommitted
        If isLoadingWebAccessSettings OrElse currentAppSettings Is Nothing Then Return
        If web_max_results_box.Value.HasValue Then
            currentAppSettings.WebSearchMaxResults = CInt(web_max_results_box.Value.Value)
            SaveAppSettings()
        Else
            web_max_results_box.Value = currentAppSettings.WebSearchMaxResults
        End If
    End Sub

    ''' <summary>Empty box = put the saved value back.</summary>
    Private Sub OnWebPageLimitCommitted(sender As Object, e As EventArgs) Handles web_page_limit_box.ValueCommitted
        If isLoadingWebAccessSettings OrElse currentAppSettings Is Nothing Then Return
        If web_page_limit_box.Value.HasValue Then
            currentAppSettings.WebPageMaxCharacters = CInt(web_page_limit_box.Value.Value)
            SaveAppSettings()
        Else
            web_page_limit_box.Value = currentAppSettings.WebPageMaxCharacters
        End If
    End Sub

    Private Sub OnWebAllowPrivateClick(sender As Object, e As RoutedEventArgs) Handles web_allow_private_switch.Click
        currentAppSettings.WebAllowPrivateAddresses = web_allow_private_switch.IsChecked.GetValueOrDefault(False)
        SaveAppSettings()
    End Sub

#End Region

#Region "Test search"

    Private Sub OnWebTestQueryKeyDown(sender As Object, e As KeyEventArgs) Handles web_test_query.KeyDown
        If e.Key = Key.Enter AndAlso web_test_search.IsEnabled Then
            e.Handled = True
            OnWebTestSearchClick(web_test_search, New RoutedEventArgs())
        End If
    End Sub

    ''' <summary>Runs a search with the current options and shows exactly what the model would receive.</summary>
    Private Async Sub OnWebTestSearchClick(sender As Object, e As RoutedEventArgs) Handles web_test_search.Click
        ' Store any option still being edited (e.g. a key just typed) before testing.
        CommitPendingSettingEdits()

        Dim query = web_test_query.Text.Trim()
        If query.Length = 0 Then Return

        web_test_search.IsEnabled = False
        web_test_output.Text = "Searching with " & WebSearchProviderOption.FindById(currentAppSettings.WebSearchProvider).DisplayName & "..."
        Try
            Dim service As New WebSearchService(currentAppSettings)
            Dim results = Await service.SearchAsync(query, CancellationToken.None)
            web_test_output.Text = WebSearchService.FormatResults(query, results)
        Catch ex As Exception
            web_test_output.Text = "Search failed: " & ex.Message
        Finally
            web_test_search.IsEnabled = True
        End Try
    End Sub

#End Region

End Class
