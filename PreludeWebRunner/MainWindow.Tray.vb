' =====================================================================
'  MainWindow.Tray.vb   (part of the MainWindow class)
'  ---------------------------------------------------------------------
'  The system tray icon, Windows notifications, and what happens when the
'  window is minimised, closed or Prelude exits.
'
'  Tray icon (llama by the clock):
'    * Shown while "Minimise to the system tray" or "Keep running in the
'      system tray" is on, or while the window is hidden.
'    * Left-click: bring the window back.
'    * Right-click: Open Prelude / Run or Stop / Open chat / Web Access /
'      Broadcast / Exit.
'    WPF has no tray icon of its own, so the Windows Forms NotifyIcon is
'    used (part of .NET Framework - no extra download).
'
'  Closing and exiting - the model ALWAYS unloads when Prelude exits:
'    * Close button: exits (stopping the model), or hides to the tray if
'      "When the window is closed" is set to keep running in the tray.
'    * Exit (tray menu), Windows shutting down / signing out: always exit.
'    * If Prelude crashes or is ended from Task Manager, Windows ends
'      llama-server anyway (see ChildProcessJob).
' =====================================================================

Imports System.ComponentModel
Imports WinForms = System.Windows.Forms

Partial Class MainWindow

#Region "Tray state"

    ''' <summary>The icon by the clock (created once on load).</summary>
    Private trayIcon As WinForms.NotifyIcon
    Private trayIconImage As System.Drawing.Icon
    Private trayMenu As WinForms.ContextMenuStrip
    Private trayBoldOpenFont As System.Drawing.Font

    ''' <summary>Right-click menu items that change with the app's state.</summary>
    Private trayRunStopItem As WinForms.ToolStripMenuItem
    Private trayOpenChatItem As WinForms.ToolStripMenuItem
    Private trayWebAccessItem As WinForms.ToolStripMenuItem
    Private trayBroadcastItem As WinForms.ToolStripMenuItem

    ''' <summary>True once the user has chosen to really exit (tray "Exit", or confirmed), so closing isn't turned into "hide".</summary>
    Private isExitRequested As Boolean

    ''' <summary>True while Windows is shutting down / signing out (no questions asked then).</summary>
    Private isSessionEnding As Boolean

    ''' <summary>True once the clean-up on exit has run (so it never runs twice).</summary>
    Private hasShutDown As Boolean

    ''' <summary>True if the "still running in the tray" tip has been shown this session (shown once only).</summary>
    Private hasShownTrayTip As Boolean

    ''' <summary>Where the tray icon image comes from (the same icon as the .exe).</summary>
    Private Shared ReadOnly TrayIconUri As New Uri("pack://application:,,,/Assets/app_icon.ico")

    ''' <summary>Tooltip text on the tray icon. Windows limits it to 63 characters.</summary>
    Private Const TrayToolTipBase As String = "Prelude Local Model Runner"
    Private Const MaxTrayToolTipLength As Integer = 63

    ''' <summary>How long a notification stays up (Windows may use its own timing instead).</summary>
    Private Const NotificationDisplayMilliseconds As Integer = 5000

#End Region

    ''' <summary>Creates the tray icon and its menu. Called once on load.</summary>
    Private Sub InitialiseTray()
        trayIconImage = LoadTrayIconImage()
        trayMenu = BuildTrayMenu()
        trayIcon = New WinForms.NotifyIcon() With {
            .Text = TrayToolTipBase,
            .Icon = trayIconImage,
            .ContextMenuStrip = trayMenu
        }
        AddHandler trayIcon.MouseClick, AddressOf OnTrayIconMouseClick
        AddHandler trayIcon.BalloonTipClicked, Sub(sender As Object, e As EventArgs) BringToFront()
        AddHandler trayIcon.BalloonTipClosed, Sub(sender As Object, e As EventArgs) UpdateTrayIconVisibility()

        ApplyTrayMenuTheme(activeTheme.IsLightMode)
        UpdateTrayIconVisibility()
        UpdateTrayMenu()
    End Sub

    ''' <summary>
    ''' Shows the window and brings it to the front - from the tray, a notification, or when Prelude
    ''' is started a second time (see SingleInstance / Application.xaml.vb).
    ''' </summary>
    Public Sub BringToFront()
        If hasShutDown Then Return
        Show()
        If WindowState = WindowState.Minimized Then WindowState = WindowState.Normal
        ' Windows doesn't always let a background program come to the front; briefly
        ' making it "always on top" does the trick without stealing it permanently.
        Topmost = True
        Activate()
        Topmost = False
        UpdateTrayIconVisibility()
    End Sub

    ''' <summary>Hides the window, leaving the tray icon (the model keeps running).</summary>
    Private Sub HideToTray(Optional suppressTip As Boolean = False)
        If trayIcon Is Nothing Then Return
        trayIcon.Visible = True
        Hide()

        ' The first time the user hides Prelude to the tray, explain where it went (skipped when Windows
        ' started it straight into the tray at sign-in - a notification at every sign-in would get annoying).
        If Not hasShownTrayTip AndAlso Not suppressTip Then
            hasShownTrayTip = True
            ShowNotification("Prelude is still running", "Click the llama icon to open it again, or right-click it for options.", force:=True)
        End If
    End Sub

    ''' <summary>True if the window is visible and not minimised (so a dialog would be seen).</summary>
    Private Function IsWindowOnScreen() As Boolean
        Return IsVisible AndAlso WindowState <> WindowState.Minimized
    End Function

#Region "Tray icon and menu"

    ''' <summary>Shows the icon only when it is useful: a tray option is on, or the window is hidden.</summary>
    Private Sub UpdateTrayIconVisibility()
        If trayIcon Is Nothing Then Return
        trayIcon.Visible = currentAppSettings.MinimiseToTray OrElse
                           currentAppSettings.CloseBehaviour = ApplicationOptions.CloseToTray OrElse
                           Not IsVisible
    End Sub

    ''' <summary>Loads the app icon at the size Windows uses in the tray.</summary>
    Private Shared Function LoadTrayIconImage() As System.Drawing.Icon
        Dim resource = Application.GetResourceStream(TrayIconUri)
        Using iconStream = resource.Stream
            Return New System.Drawing.Icon(iconStream, WinForms.SystemInformation.SmallIconSize)
        End Using
    End Function

    ''' <summary>Builds the right-click menu (themed to match Prelude).</summary>
    Private Function BuildTrayMenu() As WinForms.ContextMenuStrip
        Dim menu As New WinForms.ContextMenuStrip() With {
            .Renderer = New WinForms.ToolStripProfessionalRenderer(New TrayMenuColours(isLightMode:=False)),
            .ShowImageMargin = False,
            .ShowCheckMargin = True
        }

        Dim openItem = AddTrayMenuItem(menu, "Open Prelude", Sub() BringToFront())
        trayBoldOpenFont = New System.Drawing.Font(openItem.Font, System.Drawing.FontStyle.Bold)
        openItem.Font = trayBoldOpenFont
        menu.Items.Add(New WinForms.ToolStripSeparator())
        trayRunStopItem = AddTrayMenuItem(menu, "Run model", AddressOf OnTrayRunStopClick)
        trayOpenChatItem = AddTrayMenuItem(menu, "Open chat", Sub() OpenChatPage())
        menu.Items.Add(New WinForms.ToolStripSeparator())
        trayWebAccessItem = AddTrayMenuItem(menu, "Web Access", AddressOf OnTrayWebAccessClick)
        trayBroadcastItem = AddTrayMenuItem(menu, "Broadcast", AddressOf OnTrayBroadcastClick)
        menu.Items.Add(New WinForms.ToolStripSeparator())
        AddTrayMenuItem(menu, "Exit (unloads the model)", AddressOf ExitApplication)

        ' Refresh ticks and captions every time the menu opens, so they are always current.
        AddHandler menu.Opening, Sub(sender As Object, e As CancelEventArgs) UpdateTrayMenu()
        Return menu
    End Function

    ''' <summary>Adds one item to the tray menu.</summary>
    Private Shared Function AddTrayMenuItem(menu As WinForms.ContextMenuStrip, caption As String, onClick As Action) As WinForms.ToolStripMenuItem
        Dim item As New WinForms.ToolStripMenuItem(caption) With {.ForeColor = TrayMenuColours.DarkTextColour}
        AddHandler item.Click, Sub(sender As Object, e As EventArgs) onClick()
        menu.Items.Add(item)
        Return item
    End Function

    ''' <summary>Updates the tray menu's background and text colours to match a light or dark theme.</summary>
    Private Sub ApplyTrayMenuTheme(isLightMode As Boolean)
        If trayMenu Is Nothing Then Return
        Dim palette As New TrayMenuColours(isLightMode)
        trayMenu.Renderer = New WinForms.ToolStripProfessionalRenderer(palette)
        Dim textColour = If(isLightMode, TrayMenuColours.LightTextColour, TrayMenuColours.DarkTextColour)
        For Each item In trayMenu.Items.OfType(Of WinForms.ToolStripMenuItem)()
            item.ForeColor = textColour
        Next
    End Sub

    ''' <summary>Updates the tray menu captions / ticks and the icon's tooltip to match the current state.</summary>
    Private Sub UpdateTrayMenu()
        If trayIcon Is Nothing Then Return

        Dim selectedModel = TryCast(model_selector.SelectedItem, ModelEntry)
        Dim hasModel = selectedModel IsNot Nothing AndAlso Not selectedModel.IsPlaceholder

        Select Case currentServerState
            Case ServerState.Stopped
                trayRunStopItem.Text = If(hasModel, "Run " & selectedModel.DisplayName, "Run model")
                trayRunStopItem.Enabled = hasModel
            Case ServerState.Loading
                trayRunStopItem.Text = "Cancel loading"
                trayRunStopItem.Enabled = True
            Case ServerState.Running
                trayRunStopItem.Text = "Stop model (unload)"
                trayRunStopItem.Enabled = True
        End Select
        trayOpenChatItem.Enabled = (currentServerState = ServerState.Running)
        trayWebAccessItem.Checked = currentAppSettings.WebAccessEnabled
        trayBroadcastItem.Checked = currentAppSettings.BroadcastEnabled

        ' Tooltip: what's happening, within Windows' length limit.
        Dim status As String
        Select Case currentServerState
            Case ServerState.Loading : status = " - loading " & loadPercentShown & "%"
            Case ServerState.Running : status = " - running" & If(hasModel, ": " & selectedModel.DisplayName, String.Empty)
            Case Else : status = String.Empty
        End Select
        Dim toolTipText = TrayToolTipBase & status
        trayIcon.Text = If(toolTipText.Length > MaxTrayToolTipLength, toolTipText.Substring(0, MaxTrayToolTipLength), toolTipText)
    End Sub

    Private Sub OnTrayIconMouseClick(sender As Object, e As WinForms.MouseEventArgs)
        If e.Button = WinForms.MouseButtons.Left Then BringToFront()
    End Sub

    Private Async Sub OnTrayRunStopClick()
        If IsServerActive Then
            StopServer()
        Else
            Await StartServerAsync()
        End If
    End Sub

    Private Async Sub OnTrayWebAccessClick()
        Await SetWebAccessEnabledAsync(Not currentAppSettings.WebAccessEnabled)
    End Sub

    Private Async Sub OnTrayBroadcastClick()
        Await SetBroadcastEnabledAsync(Not currentAppSettings.BroadcastEnabled)
    End Sub

#End Region

#Region "Notifications"

    ''' <summary>
    ''' Shows a Windows notification from the tray icon - if notifications are on and Prelude isn't the
    ''' window being used right now (force:=True skips both checks, for the one-off tray tip).
    ''' </summary>
    Private Sub ShowNotification(title As String, message As String, Optional force As Boolean = False)
        If trayIcon Is Nothing Then Return
        If Not force Then
            If Not currentAppSettings.ShowNotifications Then Return
            If IsActive AndAlso IsWindowOnScreen() Then Return
        End If

        ' A notification needs the icon in the tray; it is hidden again afterwards if it isn't normally shown.
        trayIcon.Visible = True
        trayIcon.ShowBalloonTip(NotificationDisplayMilliseconds, title, message, WinForms.ToolTipIcon.Info)
    End Sub

#End Region

#Region "Minimise, close and exit"

    ''' <summary>Minimising goes to the tray when that option is on.</summary>
    Private Sub OnWindowStateChanged(sender As Object, e As EventArgs) Handles Me.StateChanged
        If WindowState = WindowState.Minimized AndAlso currentAppSettings IsNot Nothing AndAlso currentAppSettings.MinimiseToTray Then
            HideToTray()
        End If
    End Sub

    ''' <summary>Tray menu "Exit": really exit (the model is unloaded).</summary>
    Private Sub ExitApplication()
        isExitRequested = True
        Close()
    End Sub

    ''' <summary>
    ''' The window is closing: hide to the tray instead (if set to), ask first if a model is running
    ''' (if set to), and otherwise unload everything and save the window position.
    ''' </summary>
    Private Sub OnWindowClosing(sender As Object, e As CancelEventArgs) Handles Me.Closing
        If hasShutDown Then Return

        ' "Keep running in the system tray": closing just hides the window.
        If Not isExitRequested AndAlso Not isSessionEnding AndAlso
           currentAppSettings.CloseBehaviour = ApplicationOptions.CloseToTray Then
            e.Cancel = True
            HideToTray()
            Return
        End If

        ' "Ask before exiting while a model runs".
        If IsServerActive AndAlso currentAppSettings.ConfirmExitWhileRunning AndAlso Not isSessionEnding Then
            If Not IsWindowOnScreen() Then BringToFront()
            Dim exitAnyway = MessageDialog.ShowMessage(Me, "A model is running",
                "Exiting unloads the model" & If(currentAppSettings.BroadcastEnabled, " and disconnects other devices using it", String.Empty) & ".",
                "Exit", "Cancel")
            If Not exitAnyway Then
                e.Cancel = True
                isExitRequested = False
                Return
            End If
        End If

        ShutDownCleanly()
    End Sub

    ''' <summary>Windows is shutting down or signing out: unload straight away, no questions.</summary>
    Public Sub HandleSessionEnding()
        isSessionEnding = True
        ShutDownCleanly()
    End Sub

    ''' <summary>
    ''' Everything that must happen when Prelude exits, whichever way: remember the window position,
    ''' unload the model, remove the password file, let Windows sleep again, close the log file and
    ''' remove the tray icon (otherwise a "ghost" icon stays until the mouse passes over it).
    ''' </summary>
    Private Sub ShutDownCleanly()
        If hasShutDown Then Return
        hasShutDown = True

        If currentAppSettings.RememberWindowPosition Then SaveWindowPlacement()
        If llamaDownloadCancellation IsNot Nothing Then
            Try
                llamaDownloadCancellation.Cancel()
            Catch ex As ObjectDisposedException
            End Try
        End If
        If IsServerActive Then StopServer()
        ResetStartCancellation()
        LlamaServerProcess.StopAll()
        DeleteApiKeyFile()
        SleepBlocker.Allow()
        CloseServerLogFile()

        DisposeTrayResources()
    End Sub

#End Region

#Region "Tray menu colours"

    ''' <summary>Colours for the tray right-click menu, matching either dark or light Prelude themes.</summary>
    Private NotInheritable Class TrayMenuColours
        Inherits WinForms.ProfessionalColorTable

        Public Shared ReadOnly DarkTextColour As System.Drawing.Color = System.Drawing.Color.FromArgb(&HE2, &HE2, &HE2)
        Public Shared ReadOnly LightTextColour As System.Drawing.Color = System.Drawing.Color.FromArgb(&H1B, &H1B, &H1B)

        Private ReadOnly backgroundColour As System.Drawing.Color
        Private ReadOnly hoverColour As System.Drawing.Color
        Private ReadOnly lineColour As System.Drawing.Color
        Private ReadOnly checkColour As System.Drawing.Color

        Public Sub New(isLightMode As Boolean)
            If isLightMode Then
                backgroundColour = System.Drawing.Color.FromArgb(&HFA, &HFA, &HFA)
                hoverColour = System.Drawing.Color.FromArgb(&HE6, &HE6, &HE6)
                lineColour = System.Drawing.Color.FromArgb(&HD4, &HD4, &HD4)
                checkColour = System.Drawing.Color.FromArgb(&HDC, &HDC, &HDC)
            Else
                backgroundColour = System.Drawing.Color.FromArgb(&H1C, &H1C, &H1C)
                hoverColour = System.Drawing.Color.FromArgb(&H33, &H33, &H33)
                lineColour = System.Drawing.Color.FromArgb(&H3A, &H3A, &H3A)
                checkColour = System.Drawing.Color.FromArgb(&H44, &H44, &H44)
            End If
        End Sub

        Public Overrides ReadOnly Property ToolStripDropDownBackground As System.Drawing.Color
            Get
                Return backgroundColour
            End Get
        End Property
        Public Overrides ReadOnly Property MenuBorder As System.Drawing.Color
            Get
                Return lineColour
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemBorder As System.Drawing.Color
            Get
                Return hoverColour
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemSelected As System.Drawing.Color
            Get
                Return hoverColour
            End Get
        End Property
        Public Overrides ReadOnly Property ImageMarginGradientBegin As System.Drawing.Color
            Get
                Return backgroundColour
            End Get
        End Property
        Public Overrides ReadOnly Property ImageMarginGradientMiddle As System.Drawing.Color
            Get
                Return backgroundColour
            End Get
        End Property
        Public Overrides ReadOnly Property ImageMarginGradientEnd As System.Drawing.Color
            Get
                Return backgroundColour
            End Get
        End Property
        Public Overrides ReadOnly Property SeparatorDark As System.Drawing.Color
            Get
                Return lineColour
            End Get
        End Property
        Public Overrides ReadOnly Property SeparatorLight As System.Drawing.Color
            Get
                Return lineColour
            End Get
        End Property
        Public Overrides ReadOnly Property CheckBackground As System.Drawing.Color
            Get
                Return checkColour
            End Get
        End Property
        Public Overrides ReadOnly Property CheckSelectedBackground As System.Drawing.Color
            Get
                Return checkColour
            End Get
        End Property
        Public Overrides ReadOnly Property CheckPressedBackground As System.Drawing.Color
            Get
                Return checkColour
            End Get
        End Property
    End Class

#End Region

    ''' <summary>Best-effort removal of the tray icon if an unhandled error closes Prelude.</summary>
    Friend Sub HideTrayIconOnCrash()
        Try
            DisposeTrayResources()
        Catch ex As Exception
        End Try
    End Sub

    Private Sub DisposeTrayResources()
        If trayIcon IsNot Nothing Then
            trayIcon.Visible = False
            trayIcon.Dispose()
            trayIcon = Nothing
        End If
        If trayMenu IsNot Nothing Then
            trayMenu.Dispose()
            trayMenu = Nothing
        End If
        If trayBoldOpenFont IsNot Nothing Then
            trayBoldOpenFont.Dispose()
            trayBoldOpenFont = Nothing
        End If
        If trayIconImage IsNot Nothing Then
            trayIconImage.Dispose()
            trayIconImage = Nothing
        End If
    End Sub

End Class
