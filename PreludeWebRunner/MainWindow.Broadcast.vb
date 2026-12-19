' =====================================================================
'  MainWindow.Broadcast.vb   (part of the MainWindow class)
'  ---------------------------------------------------------------------
'  Broadcast: share the running model with other devices on the same
'  network (e.g. use it from another laptop in opencode, Pi or a browser).
'
'  How it works (see ServerArgumentsBuilder):
'    off                 -> llama-server listens on the Address setting (127.0.0.1 = this PC only)
'    on, no password     -> --host 0.0.0.0              (anyone on the network)
'    on, with password   -> --host 0.0.0.0 + --api-key-file (requests must send the password
'                                                         as "Authorization: Bearer <password>")
'  No second copy of Prelude is needed on the other device.
'
'  The toolbar antenna button and the switch on the Broadcast page always
'  show the same state. llama-server only reads these options when it
'  starts, so changes made while a model runs offer a restart.
' =====================================================================

Imports System.Text
Imports System.Windows.Input

Partial Class MainWindow

#Region "Broadcast state"

    ''' <summary>True if the running (or loading) server was started with Broadcast on.</summary>
    Private isRunningWithBroadcast As Boolean

    ''' <summary>Toolbar tooltip for each state.</summary>
    Private Const BroadcastOnToolTip As String = "Broadcast is on - other devices on your network can use the model. Click to turn it off."
    Private Const BroadcastOffToolTip As String = "Broadcast is off - click to share the model with other devices on your network"

    ''' <summary>Shortest password accepted (e.g. "1234" for a quick test).</summary>
    Private Const MinimumPasswordLength As Integer = 4

    ''' <summary>OpenAI-compatible apps add this to the server address.</summary>
    Private Const OpenAiApiPath As String = "/v1"

#End Region

    ''' <summary>Fills the Broadcast controls from app settings. Called once on load.</summary>
    Private Sub InitialiseBroadcast()
        broadcast_require_password_switch.IsChecked = currentAppSettings.BroadcastRequirePassword
        broadcast_password_text.Text = currentAppSettings.BroadcastPassword
        ShowBroadcastState()
        RefreshConnectionDetails()
        RefreshFirewallStatus()
    End Sub

#Region "On / off"

    ''' <summary>Antenna button in the toolbar.</summary>
    Private Async Sub OnBroadcastToolbarClick(sender As Object, e As RoutedEventArgs) Handles broadcast_model.Click
        Await SetBroadcastEnabledAsync(broadcast_model.IsChecked.GetValueOrDefault(False))
    End Sub

    ''' <summary>Switch on the Broadcast page.</summary>
    Private Async Sub OnBroadcastSwitchClick(sender As Object, e As RoutedEventArgs) Handles broadcast_switch.Click
        Await SetBroadcastEnabledAsync(broadcast_switch.IsChecked.GetValueOrDefault(False))
    End Sub

    ''' <summary>
    ''' Turns Broadcast on/off. Turning it on with "Require password" but no password creates one
    ''' automatically and opens the Broadcast page so it can be copied to the other device.
    ''' </summary>
    Private Async Function SetBroadcastEnabledAsync(enabled As Boolean) As Task
        Dim passwordWasGenerated = False
        If enabled AndAlso currentAppSettings.BroadcastRequirePassword AndAlso
           String.IsNullOrWhiteSpace(currentAppSettings.BroadcastPassword) Then
            SetBroadcastPassword(NetworkAddresses.GeneratePassword())
            passwordWasGenerated = True
        End If

        currentAppSettings.BroadcastEnabled = enabled
        SaveAppSettings()
        ShowBroadcastState()
        RefreshConnectionDetails()

        If passwordWasGenerated Then ShowAdvancedSection(nav_broadcast)

        Await OfferRestartIfRunningAsync(If(enabled, "Start broadcasting now?", "Stop broadcasting now?"))
    End Function

    ''' <summary>Makes the toolbar button and the page switch match the saved setting.</summary>
    Private Sub ShowBroadcastState()
        Dim enabled = currentAppSettings.BroadcastEnabled
        broadcast_model.IsChecked = enabled
        broadcast_switch.IsChecked = enabled
        broadcast_model.ToolTip = If(enabled, BroadcastOnToolTip, BroadcastOffToolTip)
        UpdateBroadcastStatus()
    End Sub

#End Region

#Region "Password"

    ''' <summary>Turning the password off needs confirming, because the model is then open to the whole network.</summary>
    Private Async Sub OnRequirePasswordClick(sender As Object, e As RoutedEventArgs) Handles broadcast_require_password_switch.Click
        Dim requirePassword = broadcast_require_password_switch.IsChecked.GetValueOrDefault(True)

        If Not requirePassword Then
            Dim confirmed = MessageDialog.ShowMessage(Me, "Share without a password?",
                "Anyone connected to the same network (including guests on your Wi-Fi) will be able to use the model.",
                "Share without password", "Keep password")
            If Not confirmed Then
                broadcast_require_password_switch.IsChecked = True
                Return
            End If
        ElseIf String.IsNullOrWhiteSpace(currentAppSettings.BroadcastPassword) Then
            SetBroadcastPassword(NetworkAddresses.GeneratePassword())
        End If

        currentAppSettings.BroadcastRequirePassword = requirePassword
        SaveAppSettings()
        RefreshConnectionDetails()
        If currentAppSettings.BroadcastEnabled Then Await OfferRestartIfRunningAsync("Apply the password change now?")
    End Sub

    ''' <summary>Saves a typed password when the box loses focus (too short = put the previous one back).</summary>
    Private Async Sub OnBroadcastPasswordLostFocus(sender As Object, e As KeyboardFocusChangedEventArgs) Handles broadcast_password_text.LostKeyboardFocus
        Dim typedPassword = broadcast_password_text.Text.Trim()
        Dim previousPassword = If(currentAppSettings.BroadcastPassword, String.Empty)
        If typedPassword = previousPassword Then Return

        Dim isTooShort = typedPassword.Length > 0 AndAlso typedPassword.Length < MinimumPasswordLength
        Dim isClearedWhileRequired = typedPassword.Length = 0 AndAlso currentAppSettings.BroadcastRequirePassword

        If isTooShort OrElse isClearedWhileRequired Then
            broadcast_password_text.Text = previousPassword
            MessageDialog.ShowMessage(Me, "Password too short",
                "Use at least " & MinimumPasswordLength & " characters (for example 1234), or turn off 'Require password' above. " &
                If(previousPassword.Length > 0, "The previous password has been kept.", "No password was saved."))
            Return
        End If

        currentAppSettings.BroadcastPassword = typedPassword
        SaveAppSettings()
        RefreshConnectionDetails()
        If currentAppSettings.GetEffectiveBroadcastPassword().Length > 0 Then
            Await OfferRestartIfRunningAsync("Apply the new password now?")
        End If
    End Sub

    Private Async Sub OnGeneratePasswordClick(sender As Object, e As RoutedEventArgs) Handles broadcast_generate_password.Click
        SetBroadcastPassword(NetworkAddresses.GeneratePassword())
        RefreshConnectionDetails()
        If currentAppSettings.GetEffectiveBroadcastPassword().Length > 0 Then
            Await OfferRestartIfRunningAsync("Apply the new password now?")
        End If
    End Sub

    ''' <summary>Stores a password and shows it in the box.</summary>
    Private Sub SetBroadcastPassword(password As String)
        currentAppSettings.BroadcastPassword = password
        broadcast_password_text.Text = password
        SaveAppSettings()
    End Sub

    ''' <summary>
    ''' True if Broadcast needs a password but none (or one shorter than the minimum) is set -
    ''' the model must not start like that.
    ''' </summary>
    Private Function IsBroadcastPasswordMissing() As Boolean
        Return currentAppSettings.BroadcastEnabled AndAlso currentAppSettings.BroadcastRequirePassword AndAlso
               If(currentAppSettings.BroadcastPassword, String.Empty).Trim().Length < MinimumPasswordLength
    End Function

#End Region

#Region "Connection details"

    ''' <summary>
    ''' Fills the "Connect from another device" box with this PC's network address, the chat page
    ''' address, and what to enter in opencode / Pi / any OpenAI-compatible app.
    ''' </summary>
    Private Sub RefreshConnectionDetails()
        If currentAppSettings Is Nothing Then Return

        Dim addresses = GetLocalAddressesSafely()

        Dim details As New StringBuilder()
        If addresses.Count = 0 Then
            details.AppendLine("No network connection found. Connect this PC to your Wi-Fi or network, then click Refresh addresses.")
            broadcast_connection_details.Text = details.ToString()
            UpdateBroadcastStatus()
            Return
        End If

        Dim primary = addresses.First()
        Dim serverAddress = "http://" & primary.Address & ":" & currentAppSettings.ServerPort
        Dim requiresPassword = currentAppSettings.BroadcastRequirePassword

        details.AppendLine("This PC on your network:  " & primary.Address & "   (" & primary.AdapterName & ")")
        For Each other In addresses.Skip(1)
            details.AppendLine("Also reachable at:        " & other.Address & "   (" & other.AdapterName & ")")
        Next
        details.AppendLine()
        details.AppendLine("Chat in a browser:  " & serverAddress)
        If requiresPassword Then details.AppendLine("  (the chat page asks for the password - enter it as the API key in its Settings)")
        details.AppendLine()
        details.AppendLine("Apps - opencode, Pi or any OpenAI-compatible client:")
        details.AppendLine("  Base URL:  " & serverAddress & OpenAiApiPath)
        If requiresPassword Then
            details.AppendLine("  API key:   " & If(String.IsNullOrEmpty(currentAppSettings.BroadcastPassword), "(set a password above)", currentAppSettings.BroadcastPassword))
        Else
            details.AppendLine("  API key:   none needed (some apps insist on one - any text works)")
        End If
        details.AppendLine("  Model:     any name - llama-server answers with the model that's loaded")

        broadcast_connection_details.Text = details.ToString()
        UpdateBroadcastStatus()
    End Sub

    ''' <summary>The one-line status above the connection details.</summary>
    Private Sub UpdateBroadcastStatus()
        If currentAppSettings Is Nothing OrElse broadcast_status_text Is Nothing Then Return

        If Not currentAppSettings.BroadcastEnabled Then
            broadcast_status_text.Text = "Broadcast is off. Turn it on, then run a model."
        ElseIf currentServerState = ServerState.Running AndAlso isRunningWithBroadcast Then
            broadcast_status_text.Text = "Broadcasting now - other devices can connect using the details below."
        ElseIf IsServerActive AndAlso Not isRunningWithBroadcast Then
            broadcast_status_text.Text = "Broadcast is on, but the running model was started without it - restart the model to share it."
        ElseIf currentServerState = ServerState.Loading Then
            broadcast_status_text.Text = "Broadcast is on - the model is loading."
        Else
            broadcast_status_text.Text = "Broadcast is on - it starts when you click Run."
        End If
    End Sub

    ''' <summary>Called when the server starts: remembers the Broadcast state and logs how to connect.</summary>
    Private Sub ReportBroadcastStatus()
        isRunningWithBroadcast = currentAppSettings.BroadcastEnabled
        If Not isRunningWithBroadcast Then Return

        Dim addresses = GetLocalAddressesSafely()
        Dim shownAddress = If(addresses.Count > 0, addresses.First().Address, "this PC's network address")
        AppendServerLog("[Prelude] Broadcast on: other devices can connect at http://" & shownAddress & ":" & currentAppSettings.ServerPort &
                        If(currentAppSettings.BroadcastRequirePassword, " (password required).", " (no password - anyone on the network)."))
    End Sub

    Private Sub OnCopyBaseUrlClick(sender As Object, e As RoutedEventArgs) Handles broadcast_copy_base_url.Click
        Dim addresses = GetLocalAddressesSafely()
        If addresses.Count = 0 Then Return
        CopyToClipboard("http://" & addresses.First().Address & ":" & currentAppSettings.ServerPort & OpenAiApiPath)
    End Sub

    Private Sub OnCopyPasswordClick(sender As Object, e As RoutedEventArgs) Handles broadcast_copy_password.Click
        If String.IsNullOrEmpty(currentAppSettings.BroadcastPassword) Then Return
        CopyToClipboard(currentAppSettings.BroadcastPassword)
    End Sub

    Private Sub OnRefreshAddressesClick(sender As Object, e As RoutedEventArgs) Handles broadcast_refresh_addresses.Click
        RefreshConnectionDetails()
    End Sub

    ''' <summary>Opens Windows Defender Firewall, where llama-server can be allowed on Private networks.</summary>
    Private Sub OnOpenFirewallClick(sender As Object, e As RoutedEventArgs) Handles broadcast_open_firewall.Click
        Try
            Using startedProcess = Process.Start(New ProcessStartInfo("control.exe", "firewall.cpl") With {.UseShellExecute = True})
            End Using
        Catch ex As Exception
            MessageDialog.ShowMessage(Me, "Couldn't open Windows Firewall", ex.Message)
        End Try
    End Sub

#End Region

#Region "Windows Firewall rule"

    Private isFirewallOperationBusy As Boolean

    ''' <summary>Shows whether Prelude's firewall rule currently exists and matches the current folder/port (off the UI thread).</summary>
    Private Async Sub RefreshFirewallStatus()
        If currentAppSettings Is Nothing OrElse broadcast_firewall_status Is Nothing Then Return
        Dim serverPath = currentAppSettings.GetLlamaServerPath()
        Dim port = currentAppSettings.ServerPort

        Dim status As FirewallRuleStatus
        Try
            status = Await Task.Run(Function() FirewallRule.GetStatus(serverPath, port))
        Catch ex As Exception
            broadcast_firewall_status.Text = "Couldn't check Windows Firewall: " & ex.Message
            Return
        End Try

        If Not isFirewallOperationBusy Then
            broadcast_remove_firewall_rule.IsEnabled = (status <> FirewallRuleStatus.Missing)
        End If

        Select Case status
            Case FirewallRuleStatus.MatchesCurrentSettings
                broadcast_firewall_status.Text = "Firewall rule added - other devices on your local network can connect while Broadcast is on."
            Case FirewallRuleStatus.OutOfDate
                broadcast_firewall_status.Text = "A firewall rule exists, but for a different port or llama.cpp folder - click 'Allow through firewall' to update it."
            Case Else
                broadcast_firewall_status.Text = "No firewall rule yet - on a Public network other devices will be blocked until you add it."
        End Select
    End Sub

    ''' <summary>Adds the narrow rule for the current llama-server.exe and port (one admin prompt, off the UI thread).</summary>
    Private Async Sub OnAddFirewallRuleClick(sender As Object, e As RoutedEventArgs) Handles broadcast_add_firewall_rule.Click
        Dim serverPath = currentAppSettings.GetLlamaServerPath()
        If Not IO.File.Exists(serverPath) Then
            MessageDialog.ShowMessage(Me, "llama.cpp not found", "Install or choose llama.cpp first (llama.cpp & Folders) - the rule is tied to its llama-server.exe.")
            Return
        End If

        Dim port = currentAppSettings.ServerPort
        SetFirewallButtonsBusy(True)
        Try
            Dim failure = Await Task.Run(Function() FirewallRule.Add(serverPath, port))
            If failure.Length > 0 Then MessageDialog.ShowMessage(Me, "Firewall rule not added", failure)
        Finally
            SetFirewallButtonsBusy(False)
        End Try
        RefreshFirewallStatus()
    End Sub

    Private Async Sub OnRemoveFirewallRuleClick(sender As Object, e As RoutedEventArgs) Handles broadcast_remove_firewall_rule.Click
        SetFirewallButtonsBusy(True)
        Try
            Dim failure = Await Task.Run(Function() FirewallRule.Remove())
            If failure.Length > 0 Then MessageDialog.ShowMessage(Me, "Firewall rule not removed", failure)
        Finally
            SetFirewallButtonsBusy(False)
        End Try
        RefreshFirewallStatus()
    End Sub

    Private Sub SetFirewallButtonsBusy(isBusy As Boolean)
        isFirewallOperationBusy = isBusy
        broadcast_add_firewall_rule.IsEnabled = Not isBusy
        broadcast_remove_firewall_rule.IsEnabled = Not isBusy
    End Sub

#End Region

#Region "Helpers"

    ''' <summary>
    ''' If a model is running, restarts it so a Broadcast change takes effect - asking first, doing it
    ''' automatically or leaving it, as set under Application > "When a change needs a restart".
    ''' </summary>
    Private Async Function OfferRestartIfRunningAsync(question As String) As Task
        Await OfferRestartAsync(question,
            "The running model has to restart for this to take effect. Apps on other devices will need to reconnect.")
    End Function

    ''' <summary>This PC's network addresses, or an empty list if Windows can't report them right now.</summary>
    Private Shared Function GetLocalAddressesSafely() As List(Of LocalNetworkAddress)
        Try
            Return NetworkAddresses.FindLocalAddresses()
        Catch ex As Net.NetworkInformation.NetworkInformationException
            Return New List(Of LocalNetworkAddress)()
        End Try
    End Function

    ''' <summary>Copies text, coping with the clipboard occasionally being locked by another program.</summary>
    Private Sub CopyToClipboard(text As String)
        Try
            Clipboard.SetText(text)
        Catch ex As Runtime.InteropServices.COMException
            MessageDialog.ShowMessage(Me, "Couldn't copy", "The clipboard is busy - please try again.")
        End Try
    End Sub

#End Region

End Class
