' =====================================================================
'  MainWindow.xaml.vb
'  ---------------------------------------------------------------------
'  UI behaviour for the main window. Other parts of this class live in:
'    MainWindow.Navigation.vb (settings rail), MainWindow.Settings.vb (pages + presets),
'    MainWindow.Engine.vb (llama.cpp, folders, model list), MainWindow.Server.vb (Run/Stop, chat, log),
'    MainWindow.WebAccess.vb, MainWindow.Broadcast.vb, MainWindow.Application.vb (Application page),
'    MainWindow.Tray.vb (system tray, notifications, closing / exiting).
'  This file covers:
'
'    * Opens at its minimum width on start-up (just wide enough for every
'      control), or restores the remembered position and width.
'    * Windows 11 rounded corners / border colour (the background itself is
'      always solid - see WindowBackdrop).
'    * Interface size (the Application page's scale option).
'    * Custom title bar buttons: minimise, full-width toggle, close.
'    * advanced_settings: grows the window to 4x its compact height in
'      one step, then slides the settings panel down into view (and the
'      reverse when collapsing).
'    * Keeps every navigation rail item visible (the rail never scrolls).
'
'  Why the window isn't resized frame-by-frame any more:
'    Resizing a window ~60 times a second makes Windows show each new
'    size before WPF has finished drawing into it, so the new strip
'    appears blank for a frame - that is the flicker. Resizing once and
'    animating only the content (which WPF draws smoothly) avoids it.
'
'  Controls are referenced by the x:Name given in MainWindow.xaml.
'  "Handles <control>.<event>" wires a Sub to an event without any
'  extra XAML - VB generates the connection automatically.
' =====================================================================

Imports System.Runtime.InteropServices
Imports System.Windows.Automation
Imports System.Windows.Interop
Imports System.Windows.Media.Animation
Imports System.Windows.Shell

Class MainWindow

#Region "Tunable settings"

    ''' <summary>Never open wider than this fraction of the screen (only matters for a remembered width).
    ''' Without a remembered width the window opens at its minimum width - just wide enough for every control.</summary>
    Private Const MaximumInitialWidthFractionOfScreen As Double = 0.9

    ''' <summary>Expanded height = compact height x this. 4 = the compact window plus three more of the same size below it.
    ''' (Never taller than the screen's usable height.)</summary>
    Private Const ExpandedHeightMultiplier As Double = 4.0

    ''' <summary>Smallest navigation rail item height when the window is too short for full-size items.
    ''' Below this the icons would start to touch; the rail is never allowed to scroll.</summary>
    Private Const MinimumNavRailItemHeight As Double = 22.0

    ''' <summary>A remembered position is only reused if at least this much of the title bar would be on a screen.</summary>
    Private Const MinimumVisibleTitleBarWidth As Double = 120.0

    ''' <summary>True  = the advanced settings panel slides down / up (window itself resizes in one step).
    ''' False = everything changes instantly with no animation.</summary>
    Private Const AnimateAdvancedSettingsPanel As Boolean = True

    ''' <summary>How long the opening slide (and chevron turn) takes.</summary>
    Private Const PanelOpenDurationMilliseconds As Double = 220.0

    ''' <summary>False = closing is instant: the window snaps straight back to compact.
    ''' True  = the panel slides up first, then the window shrinks. The slide leaves the window
    '''         briefly empty before it snaps shut, which reads as a stutter - hence off by default.</summary>
    Private Const AnimatePanelOnCollapse As Boolean = False

    ''' <summary>Closing slide length, only used when AnimatePanelOnCollapse is True.
    ''' Kept short to minimise the empty-window moment before the shrink.</summary>
    Private Const PanelCloseDurationMilliseconds As Double = 150.0

    ''' <summary>Rotation of the advanced_settings chevron: pointing down when collapsed, up when expanded.</summary>
    Private Const ChevronCollapsedAngle As Double = 0.0
    Private Const ChevronExpandedAngle As Double = 180.0

    ''' <summary>Outline drawn around the window on Windows 10 (Windows 11 draws its own border).</summary>
    Private Const Windows10OutlineThickness As Double = 1.0

    ''' <summary>Caption-button glyphs (Segoe Fluent Icons / Segoe MDL2 Assets).</summary>
    Private Shared ReadOnly MaximiseGlyph As String = ChrW(&HE922)
    Private Shared ReadOnly RestoreGlyph As String = ChrW(&HE923)

    ''' <summary>Caption-button tooltips.</summary>
    Private Const MaximiseToolTip As String = "Maximise"
    Private Const RestoreToolTip As String = "Restore"

#End Region

#Region "State"

    ''' <summary>Height of the window in its compact form. Measured once at start-up (0 until then).</summary>
    Private compactWindowHeight As Double

    ''' <summary>True while the advanced settings area is open (or opening).</summary>
    Private isAdvancedPanelExpanded As Boolean

    ''' <summary>True while the window itself is at its expanded height. (The window stays expanded
    ''' during the collapse slide and only shrinks once the panel has slid away.)</summary>
    Private isWindowAtExpandedHeight As Boolean

    ''' <summary>Counts slide requests, so a "collapse finished" callback from an earlier click that
    ''' was interrupted (e.g. clicked again mid-slide) can recognise it is out of date and do nothing.</summary>
    Private panelSlideRequestNumber As Integer

    ''' <summary>If expanding would run off the bottom of the screen, the window is nudged up first.
    ''' This remembers how far, so collapsing can move it back down again.</summary>
    Private expandShiftDistance As Double

    ''' <summary>
    ''' True while maximised. Prelude does its own maximise (rather than Windows') because the window's
    ''' height is normally locked: it fills the screen's usable area and opens Advanced Settings.
    ''' </summary>
    Private isMaximisedToScreen As Boolean

    ''' <summary>Where the window was before maximising, in screen pixels (restored exactly).</summary>
    Private boundsBeforeMaximise As NativeMethods.NativeRect

    ''' <summary>The same position in WPF units (for "Remember window position"), and the panel state before maximising.</summary>
    Private leftBeforeMaximise As Double
    Private topBeforeMaximise As Double
    Private widthBeforeMaximise As Double
    Private wasExpandedBeforeMaximise As Boolean
    Private expandShiftBeforeMaximise As Double

    ''' <summary>Left/right resize grab zones in normal use (taken from MainWindow.xaml); none while maximised.</summary>
    Private normalResizeBorder As Thickness

    ''' <summary>Interface size as a multiplier (1.0 = 100%), from the Application page.</summary>
    Private uiScaleFactor As Double = 1.0

    ''' <summary>Every theme available (built into Prelude plus any from app_themes.json - see ThemeManager), and the one in use.</summary>
    Private availableThemes As New List(Of ThemeDefinition)()
    Private activeTheme As New ThemeDefinition With {.Name = ThemeManager.DefaultThemeName}

    ''' <summary>
    ''' Set if app_config.json couldn't be created at start-up (see CreateAppSettingsFileIfMissing);
    ''' shown to the user once the window has loaded. Empty when there was no problem.
    ''' </summary>
    Private startupFileProblem As String = String.Empty

    ''' <summary>
    ''' True when Windows started Prelude at sign-in ("--startup" on the command line). Set by
    ''' Application.xaml.vb before the window is shown; makes "Start minimised" apply.
    ''' </summary>
    Public Property StartedByWindows As Boolean

    ''' <summary>The "Start minimised" option (read by Application.xaml.vb before the window is shown).</summary>
    Public ReadOnly Property StartsMinimised As Boolean
        Get
            Return currentAppSettings.StartMinimised
        End Get
    End Property

#End Region

#Region "Start-up"

    Public Sub New()
        ' Builds all the controls defined in MainWindow.xaml. Must be called first.
        InitializeComponent()

        ' The resize grab zones set in MainWindow.xaml (switched off while maximised, then put back).
        Dim chrome = WindowChrome.GetWindowChrome(Me)
        If chrome IsNot Nothing Then normalResizeBorder = chrome.ResizeBorderThickness

        ' App settings are needed before the window appears (interface size, remembered width).
        currentAppSettings = AppSettings.LoadOrDefault()
        ' A new installation (just the .exe) gets its app_config.json straight away.
        CreateAppSettingsFileIfMissing()
        ' Colours first, so the window never appears in the wrong theme.
        ApplyThemeFromSettings()
        FitModelSelectorToPlaceholder()
        ApplyLogoVisibility(adjustWindowWidth:=False)
        ApplyUiScaleTransform()

        SetInitialWidthFromScreen()
    End Sub

    ''' <summary>
    ''' Opens the window at the remembered width, or otherwise at its minimum width (just wide enough
    ''' for every control, including the full "No models found" text), within sensible limits.
    ''' </summary>
    Private Sub SetInitialWidthFromScreen()
        Dim workArea = SystemParameters.WorkArea
        Dim largestAllowedWidth = workArea.Width * MaximumInitialWidthFractionOfScreen

        Dim wantedWidth = MinWidth
        If HasUsableSavedPosition() Then wantedWidth = currentAppSettings.WindowWidth

        ' Never narrower than MinWidth and never wider than the cap.
        Width = Math.Min(Math.Max(wantedWidth, MinWidth), Math.Max(largestAllowedWidth, MinWidth))
    End Sub

    ''' <summary>
    ''' True if "Remember window position" is on and a position has been saved with the current layout.
    ''' (A position saved with an older layout - e.g. the 40% width - is ignored once, so the new
    ''' default width is used; the next exit saves a fresh position.)
    ''' </summary>
    Private Function HasUsableSavedPosition() As Boolean
        Return currentAppSettings.RememberWindowPosition AndAlso currentAppSettings.HasSavedWindowPosition AndAlso
               currentAppSettings.WindowWidth > 0 AndAlso
               currentAppSettings.WindowLayoutVersion = AppSettings.CurrentWindowLayoutVersion
    End Function

    ''' <summary>
    ''' Runs once the Win32 window handle exists, just before the window first appears.
    ''' Applies native styling, then measures and locks the compact height so the window
    ''' opens at the right size straight away.
    ''' </summary>
    Private Sub OnWindowSourceInitialized(sender As Object, e As EventArgs) Handles Me.SourceInitialized
        RemoveNativeCaptionStyles()

        ' Windows 11: rounded corners and a border matching the theme (nothing on Windows 10).
        WindowBackdrop.ApplyWindows11Frame(Me, useDarkMode:=Not activeTheme.IsLightMode)

        ' Windows 11 draws a thin border and rounded corners itself; Windows 10 needs our outline.
        ' (Set before measuring, because the outline adds to the height.)
        If Not WindowBackdrop.IsWindows11() Then
            window_outline.BorderThickness = New Thickness(Windows10OutlineThickness)
        End If

        compactWindowHeight = MeasureCompactWindowHeight()
        Height = compactWindowHeight
        LockWindowHeight(compactWindowHeight)
    End Sub

    ''' <summary>
    ''' Asks the window's content how tall it wants to be at the current width.
    ''' The advanced settings area is collapsed at this point, so this is exactly the compact height.
    ''' (Replaces SizeToContent, which added the height of the standard Windows title bar even
    ''' though WindowChrome has removed it - that was the extra empty strip at the bottom.)
    ''' </summary>
    Private Function MeasureCompactWindowHeight() As Double
        window_outline.Measure(New Size(Width, Double.PositiveInfinity))
        Return window_outline.DesiredSize.Height
    End Function

    ''' <summary>Runs after the first layout pass: prepares the hidden panel, positions the window, loads everything.</summary>
    Private Async Sub OnWindowLoaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        SizeAdvancedSettingsPanel()

        ' Start with the panel slid up out of sight, ready to slide down on first expand.
        SetPanelSlideInstantly(GetPanelHiddenOffset())

        PlaceWindowOnStartup()

        ' Advanced Settings: rail, pages and presets; then app settings, llama.cpp status and the model list.
        ' (Order matters: the model list pre-selects a preset family, so presets load first.)
        InitialiseNavigation()
        InitialiseSettingsPages()
        InitialiseEngineSection()
        InitialiseWebAccess()
        InitialiseBroadcast()
        InitialiseApplicationPage()
        InitialiseTray()

        ' If app_config.json couldn't be created at start-up, say so now that the window is showing.
        ReportStartupFileProblem()

        ' Started by Windows with "Start minimised" + tray: go straight to the tray (without showing a notification at every sign-in).
        If StartedByWindows AndAlso currentAppSettings.StartMinimised AndAlso currentAppSettings.MinimiseToTray Then HideToTray(suppressTip:=True)

        ' A llama-server left over from an older Prelude version (before models were always unloaded) would hold the port.
        StopLeftoverServers()

        Await RefreshModelListAsync()
        Await RunStartupActionsAsync()
    End Sub

    ''' <summary>
    ''' Creates app_config.json with the default settings if it isn't next to the .exe yet (a new
    ''' installation, or the file was deleted), so Prelude's folder always holds its settings file.
    ''' A failure is only noted here; ReportStartupFileProblem shows it once the window is on screen
    ''' (a message box shown before the main window exists would end the app when closed).
    ''' </summary>
    Private Sub CreateAppSettingsFileIfMissing()
        If File.Exists(AppPaths.AppSettingsFile) Then Return
        Try
            currentAppSettings.Save()
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is System.Security.SecurityException
            startupFileProblem = "Prelude couldn't create its settings file:" & Environment.NewLine &
                                 AppPaths.AppSettingsFile & Environment.NewLine &
                                 ex.Message
        End Try
    End Sub

    ''' <summary>
    ''' Tells the user (Server Log and a message) if app_config.json couldn't be created at start-up,
    ''' so they know why their settings won't be kept. Does nothing when everything was fine.
    ''' </summary>
    Private Sub ReportStartupFileProblem()
        If String.IsNullOrEmpty(startupFileProblem) Then Return
        AppendServerLog("[Prelude] " & startupFileProblem.Replace(Environment.NewLine, " "))

        Dim explanation = startupFileProblem & Environment.NewLine &
                          Environment.NewLine &
                          "Prelude will work, but any settings you change won't be kept after it closes." & Environment.NewLine &
                          Environment.NewLine &
                          "This usually means Prelude is in a folder Windows protects (such as Program Files) or on " &
                          "read-only storage. Move PreludeWebRunner.exe to a folder you can write to - for example one " &
                          "in your Documents - and start it again."

        ' A message owned by a minimised window would stay hidden with it (when Windows started Prelude
        ' minimised), so in that case it is shown on its own instead.
        Dim messageOwner As Window = If(WindowState = WindowState.Minimized, Nothing, Me)
        MessageDialog.ShowMessage(messageOwner, "Couldn't create the settings file", explanation)
    End Sub

    ''' <summary>
    ''' Gives the advanced settings panel a fixed height equal to the extra space the window gains
    ''' when expanded (less the small gap above it), then fits the navigation rail into it.
    ''' The panel lives inside the scaled content, so window units are divided by the interface size.
    ''' </summary>
    Private Sub SizeAdvancedSettingsPanel()
        Dim extraHeightWhenExpanded = GetExpandedWindowHeight() - compactWindowHeight
        Dim gapAbovePanel = advanced_settings_panel.Margin.Top
        advanced_settings_panel.Height = Math.Max(0, extraHeightWhenExpanded / uiScaleFactor - gapAbovePanel)
        FitNavRailToPanel()
    End Sub

    ''' <summary>
    ''' The navigation rail must never scroll. If the panel is too short for every item at full size
    ''' (small screens, large interface size), every item is made equally shorter so they all fit.
    ''' </summary>
    Private Sub FitNavRailToPanel()
        Dim standardItemHeight = CDbl(FindResource("NavRailItemHeight"))
        Dim railItems As FrameworkElement() = {
            nav_rail_toggle, nav_presets, nav_system_prompt, nav_hardware, nav_sampling, nav_penalties,
            nav_output, nav_web_access, nav_broadcast, nav_engine, nav_application
        }

        ' Height of everything in the rail that isn't an item: the items' own margins, the divider
        ' line, the gap under the bottom item and the rail's border. (Added up rather than measured,
        ' because the panel may still be hidden - and hidden elements measure as zero.)
        Dim fixedHeight = railItems.Sum(Function(railItem) railItem.Margin.Top + railItem.Margin.Bottom) +
                          nav_rail_divider.Height + nav_rail_divider.Margin.Top + nav_rail_divider.Margin.Bottom +
                          nav_rail_bottom_items.Margin.Top + nav_rail_bottom_items.Margin.Bottom +
                          nav_rail.BorderThickness.Top + nav_rail.BorderThickness.Bottom

        ' Full-size items if they fit; otherwise share the space that is left equally between them.
        Dim availableHeight = advanced_settings_panel.Height
        Dim spaceForItems = availableHeight - fixedHeight
        Dim itemHeight = standardItemHeight
        If railItems.Length * standardItemHeight > spaceForItems Then
            itemHeight = Math.Max(MinimumNavRailItemHeight, Math.Floor(spaceForItems / railItems.Length))
        End If

        For Each railItem In railItems
            railItem.Height = itemHeight
        Next
    End Sub

    ''' <summary>Uses the remembered position if it is still on a screen; otherwise centres the window.</summary>
    Private Sub PlaceWindowOnStartup()
        If HasUsableSavedPosition() AndAlso IsTitleBarOnScreen(currentAppSettings.WindowLeft, currentAppSettings.WindowTop) Then
            Left = currentAppSettings.WindowLeft
            Top = currentAppSettings.WindowTop
        Else
            CentreWindowOnScreen()
        End If
    End Sub

    ''' <summary>True if the title bar at this position would be at least partly on one of the screens.</summary>
    Private Function IsTitleBarOnScreen(windowLeft As Double, windowTop As Double) As Boolean
        Dim allScreens As New Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                   SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)
        Dim titleBarHeight = CDbl(FindResource("TitleBarHeight")) * uiScaleFactor
        Dim titleBar As New Rect(windowLeft, windowTop, Math.Max(Width, MinimumVisibleTitleBarWidth), titleBarHeight)
        Dim visiblePart = Rect.Intersect(allScreens, titleBar)
        Return Not visiblePart.IsEmpty AndAlso visiblePart.Width >= MinimumVisibleTitleBarWidth
    End Function

    ''' <summary>Stores where the window is (for "Remember window position"). Called when Prelude exits.</summary>
    Private Sub SaveWindowPlacement()
        If compactWindowHeight <= 0 Then Return

        currentAppSettings.LastSectionName = GetSelectedSectionName()

        If isMaximisedToScreen Then
            currentAppSettings.WindowLeft = leftBeforeMaximise
            currentAppSettings.WindowWidth = widthBeforeMaximise
            currentAppSettings.WindowTop = topBeforeMaximise + expandShiftBeforeMaximise
            currentAppSettings.HasSavedWindowPosition = True
            currentAppSettings.WindowLayoutVersion = AppSettings.CurrentWindowLayoutVersion
        ElseIf WindowState = WindowState.Normal Then
            currentAppSettings.WindowLeft = Left
            currentAppSettings.WindowWidth = ActualWidth
            ' If the window was nudged up to fit the expanded panel, remember where the compact window was.
            currentAppSettings.WindowTop = Top + expandShiftDistance
            currentAppSettings.HasSavedWindowPosition = True
            currentAppSettings.WindowLayoutVersion = AppSettings.CurrentWindowLayoutVersion
        ElseIf Not RestoreBounds.IsEmpty AndAlso
               Not Double.IsInfinity(RestoreBounds.Left) AndAlso Not Double.IsNaN(RestoreBounds.Left) AndAlso
               Not Double.IsInfinity(RestoreBounds.Top) AndAlso Not Double.IsNaN(RestoreBounds.Top) AndAlso
               RestoreBounds.Width > 0 Then
            ' Minimised after having been shown normally: RestoreBounds holds the normal position and width.
            currentAppSettings.WindowLeft = RestoreBounds.Left
            currentAppSettings.WindowWidth = RestoreBounds.Width
            currentAppSettings.WindowTop = RestoreBounds.Top + expandShiftDistance
            currentAppSettings.HasSavedWindowPosition = True
            currentAppSettings.WindowLayoutVersion = AppSettings.CurrentWindowLayoutVersion
        End If
        ' (If started straight into the tray minimised and exited without ever opening, RestoreBounds is
        '  Empty/-Infinity; any previously saved position is left untouched.)

        SaveAppSettings()
    End Sub

    ''' <summary>
    ''' Makes the model dropdown at least wide enough to show "No models found - see Advanced Settings"
    ''' in full: measures that text in the dropdown's own font, then adds the dropdown's inner padding
    ''' (text inset on the left, chevron space on the right). The window's minimum width grows with it
    ''' (see GetUnscaledMinimumWindowWidth), so every other control keeps its size.
    ''' </summary>
    Private Sub FitModelSelectorToPlaceholder()
        ' A few DIPs spare, so rounding or font hinting can never cut off the last letter.
        Const SpareWidth As Double = 4.0

        Dim dropdownFont As New Typeface(model_selector.FontFamily, model_selector.FontStyle, model_selector.FontWeight, model_selector.FontStretch)
        Dim measuredText As New FormattedText(NoModelsPlaceholderText, Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                              dropdownFont, model_selector.FontSize, Brushes.White, VisualTreeHelper.GetDpi(Me).PixelsPerDip)
        Dim innerPadding = CType(FindResource("ModelSelectorContentPadding"), Thickness)

        Dim neededWidth = Math.Ceiling(measuredText.WidthIncludingTrailingWhitespace + innerPadding.Left + innerPadding.Right + SpareWidth)
        model_selector.MinWidth = Math.Max(CDbl(FindResource("ModelSelectorMinimumWidth")), neededWidth)
    End Sub

    ''' <summary>
    ''' Window minimum width at 100% interface size: the theme's WindowMinimumWidth (worked out with the
    ''' dropdown at its theme minimum) plus however much wider the dropdown was made to fit its text.
    ''' </summary>
    Private Function GetUnscaledMinimumWindowWidth() As Double
        Dim extraDropdownWidth = model_selector.MinWidth - CDbl(FindResource("ModelSelectorMinimumWidth"))
        Dim minimumWidth = CDbl(FindResource("WindowMinimumWidth")) + Math.Max(0, extraDropdownWidth)

        ' Without the logo: minus the logo and its gap, plus the bit of extra left padding that makes
        ' both sides match.
        If Not currentAppSettings.ShowLogo Then minimumWidth = minimumWidth - GetLogoSpaceWidth() + GetLeftPaddingIncreaseWithoutLogo()
        Return minimumWidth
    End Function

    ''' <summary>Width the logo takes up, including the gap between it and the dropdown.</summary>
    Private Function GetLogoSpaceWidth() As Double
        Dim logoGap = CType(FindResource("AppLogoMargin"), Thickness)
        Return CDbl(FindResource("AppLogoWidth")) + logoGap.Left + logoGap.Right
    End Function

    ''' <summary>
    ''' With the logo hidden, the left padding grows to match the right (7 -> 16 with the default theme), so the dropdown and
    ''' Advanced Settings bar sit evenly in the window. This is how much it grows.
    ''' </summary>
    Private Function GetLeftPaddingIncreaseWithoutLogo() As Double
        Dim padding = CType(FindResource("MainPanelPadding"), Thickness)
        Return Math.Max(0, padding.Right - padding.Left)
    End Function

    ''' <summary>
    ''' Shows or hides the large llama logo ("Show the llama logo" on the Application page). The logo has
    ''' its own column, so hiding it just collapses that column: the dropdown and Advanced Settings bar
    ''' move left together and stay lined up. The height never changes (the logo doesn't affect it).
    ''' adjustWindowWidth = True when changed while the window is open: a window at its minimum width
    ''' stays at the (new) minimum width; a wider window keeps its width and the dropdown fills the space.
    ''' </summary>
    Private Sub ApplyLogoVisibility(adjustWindowWidth As Boolean)
        ' How close counts as "at the minimum width" (allows for rounding).
        Const MinimumWidthTolerance As Double = 1.0
        Dim wasAtMinimumWidth = adjustWindowWidth AndAlso Not isMaximisedToScreen AndAlso
                                Math.Abs(ActualWidth - MinWidth) <= MinimumWidthTolerance

        Dim showLogo = currentAppSettings.ShowLogo
        app_logo_holder.Visibility = If(showLogo, Visibility.Visible, Visibility.Collapsed)

        ' Matching side padding while the logo is hidden (this also moves the settings rail by the
        ' same few pixels, so it stays lined up under the dropdown).
        Dim padding = CType(FindResource("MainPanelPadding"), Thickness)
        If Not showLogo Then padding.Left = padding.Right
        main_panel_content.Margin = padding

        If Not adjustWindowWidth Then Return
        MinWidth = GetUnscaledMinimumWindowWidth() * uiScaleFactor
        ' A wider window just keeps its width; showing the logo again on a narrow window grows it, because MinWidth rises.
        If wasAtMinimumWidth Then Width = MinWidth
    End Sub

#Region "Interface size and window background (Application page)"

    ''' <summary>
    ''' Scales the whole window content by the Interface size option. Also scales the things WPF
    ''' doesn't scale by itself: the minimum width and the draggable title-bar height.
    ''' </summary>
    Private Sub ApplyUiScaleTransform()
        uiScaleFactor = ApplicationOptions.NormaliseUiScale(currentAppSettings.UiScalePercent) / CDbl(ApplicationOptions.DefaultUiScalePercent)
        ThemeManager.ActiveUiScaleFactor = uiScaleFactor
        window_layout.LayoutTransform = If(uiScaleFactor = 1.0, Transform.Identity, New ScaleTransform(uiScaleFactor, uiScaleFactor))

        MinWidth = GetUnscaledMinimumWindowWidth() * uiScaleFactor
        Dim chrome = WindowChrome.GetWindowChrome(Me)
        If chrome IsNot Nothing Then chrome.CaptionHeight = CDbl(FindResource("TitleBarHeight")) * uiScaleFactor
    End Sub

    ''' <summary>Applies a new Interface size while the window is open: rescale, then re-measure both heights.</summary>
    Private Sub ChangeUiScale()
        ApplyUiScaleTransform()
        If Width < MinWidth Then Width = MinWidth
        RemeasureWindowHeights()
    End Sub

    ''' <summary>
    ''' Measures the compact height again (after the interface size changed) and resizes the window
    ''' and the advanced settings panel to match, keeping it expanded or compact as it was.
    ''' </summary>
    Private Sub RemeasureWindowHeights()
        If compactWindowHeight <= 0 Then Return

        ' Measure with the panel hidden - exactly the compact window.
        Dim panelVisibility = advanced_settings_panel_host.Visibility
        advanced_settings_panel_host.Visibility = Visibility.Collapsed
        MinHeight = 0
        MaxHeight = Double.PositiveInfinity
        UpdateLayout()
        compactWindowHeight = MeasureCompactWindowHeight()
        advanced_settings_panel_host.Visibility = panelVisibility

        SizeAdvancedSettingsPanel()
        Dim targetHeight = If(isWindowAtExpandedHeight, GetExpandedWindowHeight(), compactWindowHeight)
        SetWindowTopAndHeight(Top, targetHeight)
        LockWindowHeight(targetHeight)
        SetPanelSlideInstantly(If(isAdvancedPanelExpanded, 0.0, GetPanelHiddenOffset()))
    End Sub

    Private lastLoggedThemeProblemsSignature As String = String.Empty

    ''' <summary>
    ''' Applies the chosen colour theme: re-colours every control (the solid window background too, as
    ''' it is a DynamicResource), swaps the logo, updates the tray menu colours, and on Windows 11 matches
    ''' the border to a light or dark theme. Instant - no restart needed.
    ''' Any problems in the theme files are listed in the Server Log whenever they change.
    ''' </summary>
    Private Sub ApplyThemeFromSettings(Optional forceReload As Boolean = False)
        availableThemes = ThemeManager.LoadThemes(forceReload)
        activeTheme = ThemeManager.FindTheme(availableThemes, currentAppSettings.ThemeName)
        ThemeManager.Apply(activeTheme, Application.Current.Resources)
        app_logo.Source = ThemeManager.GetLogoSource(activeTheme)
        ApplyTrayMenuTheme(activeTheme.IsLightMode)

        ' Windows 11 border colour (needs the window's handle, which exists only after SourceInitialized).
        If New WindowInteropHelper(Me).Handle <> IntPtr.Zero Then WindowBackdrop.ApplyWindows11Frame(Me, useDarkMode:=Not activeTheme.IsLightMode)

        LogThemeLoadProblemsIfChanged()
    End Sub

    ''' <summary>Writes any new theme load warnings to the Server Log without repeating identical ones.</summary>
    Private Sub LogThemeLoadProblemsIfChanged()
        Dim signature = String.Join(Environment.NewLine, ThemeManager.LastLoadProblems)
        If String.Equals(signature, lastLoggedThemeProblemsSignature, StringComparison.Ordinal) Then Return
        lastLoggedThemeProblemsSignature = signature
        For Each problem In ThemeManager.LastLoadProblems
            AppendServerLog("[Prelude] " & problem)
        Next
    End Sub

#End Region

    ''' <summary>
    ''' Centres the window horizontally. Vertically it is placed so that the *expanded* window would be
    ''' centred - that way opening Advanced Settings normally never needs to move the window.
    ''' </summary>
    Private Sub CentreWindowOnScreen()
        Dim workArea = GetCurrentMonitorWorkArea()
        Left = workArea.Left + (workArea.Width - ActualWidth) / 2
        Top = workArea.Top + Math.Max(0, (workArea.Height - GetExpandedWindowHeight()) / 2)
    End Sub

#End Region

#Region "Title bar buttons"

    Private Sub OnMinimiseWindowClick(sender As Object, e As RoutedEventArgs) Handles minimize_window.Click
        SystemCommands.MinimizeWindow(Me)
    End Sub

    ''' <summary>
    ''' Maximise: fill the screen (minus the taskbar) with Advanced Settings open.
    ''' Restore: go back to exactly the size, position and Advanced Settings state from before.
    ''' </summary>
    Private Sub OnMaximiseRestoreWindowClick(sender As Object, e As RoutedEventArgs) Handles maximize_restore_window.Click
        If isMaximisedToScreen Then
            RestoreFromMaximised(collapseAdvancedSettings:=False)
        Else
            MaximiseToScreen()
        End If
    End Sub

    ''' <summary>Fills the current monitor's usable area and opens Advanced Settings (without the slide).</summary>
    Private Sub MaximiseToScreen()
        If compactWindowHeight <= 0 Then Return
        Dim windowHandle = New WindowInteropHelper(Me).Handle
        If windowHandle = IntPtr.Zero Then Return
        If WindowState <> WindowState.Normal Then WindowState = WindowState.Normal

        ' Remember everything needed to come back exactly.
        NativeMethods.GetWindowRect(windowHandle, boundsBeforeMaximise)
        leftBeforeMaximise = Left
        topBeforeMaximise = Top
        widthBeforeMaximise = ActualWidth
        wasExpandedBeforeMaximise = isAdvancedPanelExpanded
        expandShiftBeforeMaximise = expandShiftDistance

        ' Open Advanced Settings straight away (no slide - the window is about to change size anyway).
        panelSlideRequestNumber += 1
        isAdvancedPanelExpanded = True
        advanced_settings.IsChecked = True
        advanced_settings_panel_host.Visibility = Visibility.Visible
        SetChevronAngleInstantly(ChevronExpandedAngle)

        ' Fill the monitor's work area, using its exact pixel rectangle.
        isMaximisedToScreen = True
        isWindowAtExpandedHeight = True
        expandShiftDistance = 0
        Dim workAreaPixels = GetCurrentMonitorWorkAreaPixels()
        Dim workArea = GetCurrentMonitorWorkArea()
        MinHeight = 0
        MaxHeight = Double.PositiveInfinity
        NativeMethods.SetWindowPos(windowHandle, IntPtr.Zero, workAreaPixels.Left, workAreaPixels.Top,
                                   workAreaPixels.Right - workAreaPixels.Left, workAreaPixels.Bottom - workAreaPixels.Top,
                                   NativeMethods.SWP_NOZORDER Or NativeMethods.SWP_NOACTIVATE)
        ' SetWindowPos updates Left/Top accurately across mixed-DPI monitors; lock Width/Height in WPF units.
        Width = workArea.Width
        LockWindowHeight(workArea.Height)

        ' No edge-resizing while maximised; the panel fills the new height.
        SetResizeBorder(New Thickness(0))
        SizeAdvancedSettingsPanel()
        SetPanelSlideInstantly(0.0)
        UpdateMaximiseRestoreButton()
    End Sub

    ''' <summary>
    ''' Returns from maximised to the size and position from before. collapseAdvancedSettings = True
    ''' (the Advanced Settings bar was clicked) returns to the compact window instead, at the same place.
    ''' </summary>
    Private Sub RestoreFromMaximised(collapseAdvancedSettings As Boolean)
        If Not isMaximisedToScreen Then Return
        Dim windowHandle = New WindowInteropHelper(Me).Handle
        isMaximisedToScreen = False
        SetResizeBorder(normalResizeBorder)

        Dim restoreExpanded = wasExpandedBeforeMaximise AndAlso Not collapseAdvancedSettings
        Dim restoredBounds = boundsBeforeMaximise
        Dim restoredTop = topBeforeMaximise
        Dim restoredWidth = Math.Max(widthBeforeMaximise, MinWidth)
        Dim restoredHeight As Double

        If restoreExpanded = wasExpandedBeforeMaximise Then
            ' Same expanded / compact state as before (re-using current compactWindowHeight in case Interface size changed while maximised).
            expandShiftDistance = expandShiftBeforeMaximise
            restoredHeight = If(restoreExpanded, GetExpandedWindowHeight(), compactWindowHeight)
        Else
            ' It was expanded before, but should now be compact: drop back to where the compact window was.
            Dim dpi = VisualTreeHelper.GetDpi(Me)
            restoredBounds.Top += CInt(Math.Round(expandShiftBeforeMaximise * dpi.DpiScaleY))
            restoredTop = topBeforeMaximise + expandShiftBeforeMaximise
            expandShiftDistance = 0
            restoredHeight = compactWindowHeight
        End If

        Dim currentDpi = VisualTreeHelper.GetDpi(Me)
        restoredBounds.Right = restoredBounds.Left + CInt(Math.Round(restoredWidth * currentDpi.DpiScaleX))
        restoredBounds.Bottom = restoredBounds.Top + CInt(Math.Round(restoredHeight * currentDpi.DpiScaleY))

        ' Advanced Settings open or closed to match.
        panelSlideRequestNumber += 1
        isAdvancedPanelExpanded = restoreExpanded
        isWindowAtExpandedHeight = restoreExpanded
        advanced_settings.IsChecked = restoreExpanded
        advanced_settings_panel_host.Visibility = If(restoreExpanded, Visibility.Visible, Visibility.Collapsed)
        SetChevronAngleInstantly(If(restoreExpanded, ChevronExpandedAngle, ChevronCollapsedAngle))

        ' Put the window back.
        MinHeight = 0
        MaxHeight = Double.PositiveInfinity
        If windowHandle <> IntPtr.Zero Then
            NativeMethods.SetWindowPos(windowHandle, IntPtr.Zero, restoredBounds.Left, restoredBounds.Top,
                                       restoredBounds.Right - restoredBounds.Left, restoredBounds.Bottom - restoredBounds.Top,
                                       NativeMethods.SWP_NOZORDER Or NativeMethods.SWP_NOACTIVATE)
        Else
            Left = leftBeforeMaximise
            Top = restoredTop
        End If
        Width = restoredWidth
        LockWindowHeight(restoredHeight)

        SizeAdvancedSettingsPanel()
        SetPanelSlideInstantly(If(restoreExpanded, 0.0, GetPanelHiddenOffset()))
        UpdateMaximiseRestoreButton()
    End Sub

    ''' <summary>Sets the left/right resize grab zones (none while maximised).</summary>
    Private Sub SetResizeBorder(border As Thickness)
        Dim chrome = WindowChrome.GetWindowChrome(Me)
        If chrome IsNot Nothing Then chrome.ResizeBorderThickness = border
    End Sub

    Private Sub OnCloseWindowClick(sender As Object, e As RoutedEventArgs) Handles close_window.Click
        SystemCommands.CloseWindow(Me)
    End Sub

    ''' <summary>Shows the "restore" glyph while maximised, otherwise the "maximise" glyph.</summary>
    Private Sub UpdateMaximiseRestoreButton()
        Dim toolTipText = If(isMaximisedToScreen, RestoreToolTip, MaximiseToolTip)
        maximize_restore_window.Content = If(isMaximisedToScreen, RestoreGlyph, MaximiseGlyph)
        maximize_restore_window.ToolTip = toolTipText
        AutomationProperties.SetName(maximize_restore_window, toolTipText)
    End Sub

#End Region

#Region "Toolbar buttons (handled in partial files)"

    ' Run / Stop and the model-chat button are in MainWindow.Server.vb.

    ' Web Access (web_access) is in MainWindow.WebAccess.vb.

    ' Broadcast (broadcast_model) is in MainWindow.Broadcast.vb.

#End Region

#Region "Advanced settings expand / collapse"

    ''' <summary>advanced_settings is a ToggleButton: checked = expanded.</summary>
    Private Sub OnAdvancedSettingsClick(sender As Object, e As RoutedEventArgs) Handles advanced_settings.Click
        Dim shouldExpand = advanced_settings.IsChecked.GetValueOrDefault(False)
        SetAdvancedPanelExpanded(shouldExpand)
    End Sub

    ''' <summary>
    ''' Expanding : grow the window in one step, then slide the panel down into view.
    ''' Collapsing: shrink the window in one step (optionally sliding the panel up first,
    '''             see AnimatePanelOnCollapse).
    ''' </summary>
    Private Sub SetAdvancedPanelExpanded(expand As Boolean)
        ' Ignore clicks before the compact height has been measured.
        If compactWindowHeight <= 0 Then Return

        ' Closing Advanced Settings while maximised: restore, straight to the compact window.
        If isMaximisedToScreen Then
            If Not expand Then RestoreFromMaximised(collapseAdvancedSettings:=True)
            Return
        End If

        isAdvancedPanelExpanded = expand

        ' Height changes are ignored while minimised/maximised, so make sure we're in the normal state.
        If WindowState <> WindowState.Normal Then WindowState = WindowState.Normal

        ' Mark this as the latest request (makes any earlier, unfinished collapse out of date).
        panelSlideRequestNumber += 1

        If expand Then
            GrowWindowToExpandedHeight()
            advanced_settings_panel_host.Visibility = Visibility.Visible
            SlidePanel(0.0, ChevronExpandedAngle,
                       AnimateAdvancedSettingsPanel, PanelOpenDurationMilliseconds, Nothing)
        Else
            Dim thisRequestNumber = panelSlideRequestNumber
            Dim animateThisCollapse = AnimateAdvancedSettingsPanel AndAlso AnimatePanelOnCollapse
            ' When not animated, the "finished" step (hide panel + shrink window) runs immediately.
            SlidePanel(GetPanelHiddenOffset(), ChevronCollapsedAngle,
                       animateThisCollapse, PanelCloseDurationMilliseconds,
                       Sub() OnCollapseSlideFinished(thisRequestNumber))
        End If
    End Sub

    ''' <summary>Called when the collapse slide ends: hides the panel and shrinks the window.</summary>
    Private Sub OnCollapseSlideFinished(requestNumber As Integer)
        ' Do nothing if the user has clicked again since this collapse started.
        If requestNumber <> panelSlideRequestNumber OrElse isAdvancedPanelExpanded Then Return

        advanced_settings_panel_host.Visibility = Visibility.Collapsed
        ShrinkWindowToCompactHeight()
    End Sub

    ''' <summary>
    ''' Moves the panel (and turns the chevron) to the given position - animated over
    ''' durationMilliseconds, or instantly if animate is False. Runs onFinished (if given) at the end.
    ''' </summary>
    Private Sub SlidePanel(targetOffset As Double, targetChevronAngle As Double,
                           animate As Boolean, durationMilliseconds As Double,
                           onFinished As Action)
        If Not animate Then
            SetPanelSlideInstantly(targetOffset)
            SetChevronAngleInstantly(targetChevronAngle)
            If onFinished IsNot Nothing Then onFinished()
            Return
        End If

        ' Both animations share the same length and easing so the chevron turns in step with the slide.
        ' No "From" value is given, so each starts from wherever it currently is - clicking again
        ' mid-slide simply reverses smoothly.
        Dim duration As New Duration(TimeSpan.FromMilliseconds(durationMilliseconds))
        Dim easing As New CubicEase With {.EasingMode = EasingMode.EaseInOut}

        Dim slideAnimation As New DoubleAnimation(targetOffset, duration) With {.EasingFunction = easing}
        Dim chevronAnimation As New DoubleAnimation(targetChevronAngle, duration) With {.EasingFunction = easing}

        If onFinished IsNot Nothing Then
            AddHandler slideAnimation.Completed, Sub(sender As Object, e As EventArgs) onFinished()
        End If

        advanced_settings_panel_slide.BeginAnimation(TranslateTransform.YProperty, slideAnimation)
        advanced_settings_chevron_rotation.BeginAnimation(RotateTransform.AngleProperty, chevronAnimation)
    End Sub

    ''' <summary>Places the panel at an offset immediately, cancelling any running slide.</summary>
    Private Sub SetPanelSlideInstantly(offset As Double)
        advanced_settings_panel_slide.BeginAnimation(TranslateTransform.YProperty, Nothing)
        advanced_settings_panel_slide.Y = offset
    End Sub

    ''' <summary>Sets the chevron angle immediately, cancelling any running turn.</summary>
    Private Sub SetChevronAngleInstantly(angle As Double)
        advanced_settings_chevron_rotation.BeginAnimation(RotateTransform.AngleProperty, Nothing)
        advanced_settings_chevron_rotation.Angle = angle
    End Sub

    ''' <summary>How far up the panel must move to be completely hidden under the advanced_settings bar.</summary>
    Private Function GetPanelHiddenOffset() As Double
        Return -(advanced_settings_panel.Height + advanced_settings_panel.Margin.Top)
    End Function

    ''' <summary>Resizes the window to the expanded height in one step (moving it up first if needed).</summary>
    Private Sub GrowWindowToExpandedHeight()
        ' Already expanded (e.g. clicked again during the collapse slide) - nothing to resize.
        If isWindowAtExpandedHeight Then Return

        ' The window may have moved to a different screen since the panel was sized.
        SizeAdvancedSettingsPanel()
        SetPanelSlideInstantly(GetPanelHiddenOffset())

        Dim expandedHeight = GetExpandedWindowHeight()
        Dim targetTop = CalculateExpandedTop(expandedHeight)

        ' Raise the height limit first so the new size is allowed, then resize, then lock it.
        MaxHeight = expandedHeight
        SetWindowTopAndHeight(targetTop, expandedHeight)
        LockWindowHeight(expandedHeight)

        isWindowAtExpandedHeight = True
    End Sub

    ''' <summary>Resizes the window back to compact in one step (moving it back down if it was nudged up).</summary>
    Private Sub ShrinkWindowToCompactHeight()
        If Not isWindowAtExpandedHeight Then Return

        Dim restoredTop = Top + expandShiftDistance
        expandShiftDistance = 0

        ' Lower the height limit first so the smaller size is allowed, then resize, then lock it.
        MinHeight = compactWindowHeight
        SetWindowTopAndHeight(restoredTop, compactWindowHeight)
        LockWindowHeight(compactWindowHeight)

        isWindowAtExpandedHeight = False
    End Sub

    ''' <summary>
    ''' Works out where the top edge should be when expanded: if the bottom would go off-screen,
    ''' move up just enough (but never above the top of the screen), and remember by how much.
    ''' </summary>
    Private Function CalculateExpandedTop(expandedHeight As Double) As Double
        Dim workArea = GetCurrentMonitorWorkArea()
        Dim overflowBelowScreen = (Top + expandedHeight) - workArea.Bottom
        Dim roomAbove = Top - workArea.Top
        expandShiftDistance = Math.Min(Math.Max(0, overflowBelowScreen), Math.Max(0, roomAbove))
        Return Top - expandShiftDistance
    End Function

    ''' <summary>
    ''' Expanded height = compact height x ExpandedHeightMultiplier, but never taller than the screen.
    ''' While maximised it is the whole usable screen height.
    ''' </summary>
    Private Function GetExpandedWindowHeight() As Double
        Dim screenHeight = GetCurrentMonitorWorkArea().Height
        If isMaximisedToScreen Then Return screenHeight
        Dim wantedHeight = compactWindowHeight * ExpandedHeightMultiplier
        Return Math.Max(compactWindowHeight, Math.Min(wantedHeight, screenHeight))
    End Function

#End Region

#Region "Helpers"

    ''' <summary>Fixes the window height so the user can only resize the width.</summary>
    Private Sub LockWindowHeight(lockedHeight As Double)
        MinHeight = lockedHeight
        MaxHeight = lockedHeight
    End Sub

    ''' <summary>
    ''' Moves the top edge and changes the height in a single native call, so a "move up and grow"
    ''' can't show on screen as two separate jumps.
    ''' </summary>
    Private Sub SetWindowTopAndHeight(newTop As Double, newHeight As Double)
        Dim windowHandle = New WindowInteropHelper(Me).Handle
        Dim currentBounds As New NativeMethods.NativeRect()

        If windowHandle <> IntPtr.Zero AndAlso NativeMethods.GetWindowRect(windowHandle, currentBounds) Then
            ' Windows works in physical pixels; WPF in DIPs. Convert using this window's DPI scale.
            ' The new top is worked out as an offset from the current pixel position, which avoids
            ' any assumptions about how multi-monitor coordinates map between the two systems.
            Dim dpi = VisualTreeHelper.GetDpi(Me)
            Dim topPixels = currentBounds.Top + CInt(Math.Round((newTop - Top) * dpi.DpiScaleY))
            Dim heightPixels = CInt(Math.Round(newHeight * dpi.DpiScaleY))
            Dim widthPixels = currentBounds.Right - currentBounds.Left

            NativeMethods.SetWindowPos(windowHandle, IntPtr.Zero,
                                       currentBounds.Left, topPixels, widthPixels, heightPixels,
                                       NativeMethods.SWP_NOZORDER Or NativeMethods.SWP_NOACTIVATE)
        End If

        ' Keep WPF's own properties in agreement with the real window
        ' (no visible effect - the window is already there).
        Top = newTop
        Height = newHeight
    End Sub

    ''' <summary>The usable area (excluding the taskbar) of the window's monitor in screen pixels.</summary>
    Private Function GetCurrentMonitorWorkAreaPixels() As NativeMethods.NativeRect
        Dim windowHandle = New WindowInteropHelper(Me).Handle
        Dim monitorHandle = NativeMethods.MonitorFromWindow(windowHandle, NativeMethods.MONITOR_DEFAULTTONEAREST)
        Dim info As New NativeMethods.MonitorInfo()
        info.Size = Marshal.SizeOf(GetType(NativeMethods.MonitorInfo))

        If monitorHandle <> IntPtr.Zero AndAlso NativeMethods.GetMonitorInfo(monitorHandle, info) Then Return info.WorkArea

        ' Fallback: the primary monitor's work area, converted from WPF units.
        Dim dpi = VisualTreeHelper.GetDpi(Me)
        Dim area = SystemParameters.WorkArea
        Return New NativeMethods.NativeRect With {
            .Left = CInt(area.Left * dpi.DpiScaleX), .Top = CInt(area.Top * dpi.DpiScaleY),
            .Right = CInt(area.Right * dpi.DpiScaleX), .Bottom = CInt(area.Bottom * dpi.DpiScaleY)
        }
    End Function

    ''' <summary>
    ''' The usable area (excluding the taskbar) of whichever monitor the window is on, in WPF units.
    ''' Falls back to the primary monitor if the lookup fails.
    ''' </summary>
    Private Function GetCurrentMonitorWorkArea() As Rect
        Dim windowHandle = New WindowInteropHelper(Me).Handle
        Dim monitorHandle = NativeMethods.MonitorFromWindow(windowHandle, NativeMethods.MONITOR_DEFAULTTONEAREST)

        Dim info As New NativeMethods.MonitorInfo()
        info.Size = Marshal.SizeOf(GetType(NativeMethods.MonitorInfo))

        If monitorHandle = IntPtr.Zero OrElse Not NativeMethods.GetMonitorInfo(monitorHandle, info) Then
            Return SystemParameters.WorkArea
        End If

        ' Windows reports physical pixels; convert through WPF's presentation transform so mixed-DPI
        ' multi-monitor setups map to the exact same virtual coordinates WPF uses for Left / Top.
        Dim work = info.WorkArea
        Dim source = PresentationSource.FromVisual(Me)
        If source IsNot Nothing AndAlso source.CompositionTarget IsNot Nothing Then
            Dim transform = source.CompositionTarget.TransformFromDevice
            Dim topLeft = transform.Transform(New Point(work.Left, work.Top))
            Dim bottomRight = transform.Transform(New Point(work.Right, work.Bottom))
            Return New Rect(topLeft, bottomRight)
        End If

        Dim dpi = VisualTreeHelper.GetDpi(Me)
        Return New Rect(work.Left / dpi.DpiScaleX,
                        work.Top / dpi.DpiScaleY,
                        (work.Right - work.Left) / dpi.DpiScaleX,
                        (work.Bottom - work.Top) / dpi.DpiScaleY)
    End Function

    ''' <summary>
    ''' Removes two native window styles:
    '''   WS_SYSMENU     - stops Windows ever drawing its own min/max/close behind ours.
    '''   WS_MAXIMIZEBOX - prevents Windows' own maximise (title double-click, drag-to-top, Win+Up),
    '''                    since the height is normally locked; our button does Prelude's own maximise
    '''                    (fill the screen with Advanced Settings open) instead.
    ''' Minimise (including clicking the taskbar button) still works.
    ''' </summary>
    Private Sub RemoveNativeCaptionStyles()
        Dim windowHandle = New WindowInteropHelper(Me).Handle
        Dim currentStyle = NativeMethods.GetWindowLong(windowHandle, NativeMethods.GWL_STYLE)
        Dim stylesToRemove = NativeMethods.WS_SYSMENU Or NativeMethods.WS_MAXIMIZEBOX
        NativeMethods.SetWindowLong(windowHandle, NativeMethods.GWL_STYLE, currentStyle And Not stylesToRemove)
    End Sub

#End Region

End Class
