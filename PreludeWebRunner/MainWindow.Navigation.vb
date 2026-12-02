' =====================================================================
'  MainWindow.Navigation.vb   (part of the MainWindow class)
'  ---------------------------------------------------------------------
'  The left-hand navigation rail of the Advanced Settings panel.
'
'    * Icons sit in a fixed column and never move.
'    * The hamburger button widens the rail over the pages, sliding the
'      section names out to the right. It is an overlay - the pages
'      underneath don't move.
'    * Clicking a section shows its page; if the rail was open, it closes.
'    * Clicking the dimmed page area also closes the rail.
'    * Hovering an icon shows the section name as a tooltip.
'    * The rail never scrolls - see FitNavRailToPanel in MainWindow.xaml.vb.
'      Each page is its own ScrollViewer, so long pages scroll instead.
'    * Application (gear) is the last item, under llama.cpp & Folders; its page also holds the
'      Server Log.
' =====================================================================

Imports System.Windows.Input
Imports System.Windows.Media.Animation

Partial Class MainWindow

#Region "Navigation settings"

    ''' <summary>How long the rail takes to slide open / closed.</summary>
    Private Const NavRailSlideDurationMilliseconds As Double = 180.0

    ''' <summary>Hamburger tooltip text for each state.</summary>
    Private Const NavRailOpenToolTip As String = "Show section names"
    Private Const NavRailCloseToolTip As String = "Hide section names"

#End Region

#Region "Navigation state"

    ''' <summary>True while the rail is showing section names.</summary>
    Private isNavRailOpen As Boolean

    ''' <summary>Which page belongs to which rail item.</summary>
    Private sectionPages As Dictionary(Of RadioButton, FrameworkElement)

#End Region

    ''' <summary>Links rail items to their pages and shows the first page. Called once on load.</summary>
    Private Sub InitialiseNavigation()
        sectionPages = New Dictionary(Of RadioButton, FrameworkElement) From {
            {nav_presets, page_presets},
            {nav_system_prompt, page_system_prompt},
            {nav_hardware, page_hardware},
            {nav_sampling, page_sampling},
            {nav_penalties, page_penalties},
            {nav_output, page_output},
            {nav_web_access, page_web_access},
            {nav_broadcast, page_broadcast},
            {nav_engine, page_engine},
            {nav_application, page_application}
        }

        For Each navItem In sectionPages.Keys
            AddHandler navItem.Checked, AddressOf OnNavItemChecked
            AddHandler navItem.Click, AddressOf OnNavItemClick
        Next

        ' Re-open the last section if "Remember window position" is on; otherwise start at Model Presets.
        Dim rememberedItem = If(currentAppSettings.RememberWindowPosition, FindSectionByName(currentAppSettings.LastSectionName), Nothing)
        SelectSection(If(rememberedItem, nav_presets))
    End Sub

    ''' <summary>x:Name of the selected rail item (saved so the same section re-opens next time).</summary>
    Private Function GetSelectedSectionName() As String
        If sectionPages Is Nothing Then Return String.Empty
        Dim selectedItem = sectionPages.Keys.FirstOrDefault(Function(navItem) navItem.IsChecked.GetValueOrDefault(False))
        Return If(selectedItem Is Nothing, String.Empty, selectedItem.Name)
    End Function

    ''' <summary>The rail item with this x:Name, or Nothing.</summary>
    Private Function FindSectionByName(sectionName As String) As RadioButton
        If String.IsNullOrEmpty(sectionName) Then Return Nothing
        Return sectionPages.Keys.FirstOrDefault(Function(navItem) navItem.Name = sectionName)
    End Function

    ''' <summary>Selects a section from code (e.g. jump to the Server Log after an error).</summary>
    Private Sub SelectSection(navItem As RadioButton)
        navItem.IsChecked = True
        ShowSectionPage(navItem)
    End Sub

#Region "Event handlers"

    ''' <summary>A rail item became selected: show its page.</summary>
    Private Sub OnNavItemChecked(sender As Object, e As RoutedEventArgs)
        ShowSectionPage(DirectCast(sender, RadioButton))
    End Sub

    ''' <summary>Any click on a rail item closes the open rail (the item stays selected).</summary>
    Private Sub OnNavItemClick(sender As Object, e As RoutedEventArgs)
        If isNavRailOpen Then SetNavRailOpen(False)
    End Sub

    Private Sub OnNavRailToggleClick(sender As Object, e As RoutedEventArgs) Handles nav_rail_toggle.Click
        SetNavRailOpen(Not isNavRailOpen)
    End Sub

    ''' <summary>Clicking the dimmed area beside the open rail closes it.</summary>
    Private Sub OnNavRailDismissLayerMouseDown(sender As Object, e As MouseButtonEventArgs) Handles nav_rail_dismiss_layer.MouseLeftButtonDown
        SetNavRailOpen(False)
        e.Handled = True
    End Sub

#End Region

#Region "Helpers"

    ''' <summary>Shows only the page linked to the given rail item.</summary>
    Private Sub ShowSectionPage(selectedItem As RadioButton)
        If sectionPages Is Nothing Then Return
        For Each pair In sectionPages
            pair.Value.Visibility = If(pair.Key Is selectedItem, Visibility.Visible, Visibility.Collapsed)
        Next
    End Sub

    ''' <summary>Slides the rail open (names visible) or closed (icons only).</summary>
    Private Sub SetNavRailOpen(open As Boolean)
        isNavRailOpen = open

        Dim targetWidth = CDbl(FindResource(If(open, "NavRailExpandedWidth", "NavRailCollapsedWidth")))
        Dim slide As New DoubleAnimation(targetWidth, New Duration(TimeSpan.FromMilliseconds(NavRailSlideDurationMilliseconds))) With {
            .EasingFunction = New CubicEase With {.EasingMode = EasingMode.EaseOut}
        }
        nav_rail.BeginAnimation(WidthProperty, slide)

        nav_rail_dismiss_layer.Visibility = If(open, Visibility.Visible, Visibility.Collapsed)
        nav_rail_toggle.ToolTip = If(open, NavRailCloseToolTip, NavRailOpenToolTip)
    End Sub

#End Region

End Class
