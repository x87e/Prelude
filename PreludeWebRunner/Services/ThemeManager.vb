' =====================================================================
'  ThemeManager.vb
'  ---------------------------------------------------------------------
'  Colour themes. Every colour in Prelude is a named "brush" in
'  Themes\DarkTheme.xaml (e.g. TextPrimaryBrush, RunButtonBorderBrush),
'  and every control uses them as DynamicResource - so replacing a brush
'  re-colours the whole app instantly, without a restart.
'
'  Themes are JSON files built into the .exe (Themes\*.json in the
'  source, compiled in as resources - see BuiltInFiles): Dark, Light,
'  Prelude, Cyber Magenta, Electric Cyan and Amber. Prelude only reads
'  them from inside itself; it never reads or writes theme files on disk.
'  Each one looks like this:
'
'    {
'      "name":    "Prelude",            shown in the Theme dropdown (default: the file name)
'      "mode":    "dark",               "dark" or "light": the Windows 11 window border colour
'      "logo":    "olive",              grey, olive, darkgrey, magenta or cyan
'      "basedOn": "Dark",               optional: start from another theme's colours
'      "colors":  { "TextPrimary": "#BFBFBA", "RunButtonBorder": "olive", ... }
'    }
'
'  Colour names are the brush names without "Brush" (Themes\dark.json
'  lists them all). Values can be #RGB, #RRGGBB, #AARRGGBB (AA = opacity)
'  or a standard colour name such as "white" or "darkolivegreen". Any
'  colour a theme leaves out keeps the Dark theme's value (or its basedOn
'  theme's).
'
'  To add a theme: add its .json file to Themes, a <Resource> line in the
'  .vbproj and its path to BuiltInFiles.BuiltInThemeFiles.
' =====================================================================

Imports System.IO
Imports System.Web.Script.Serialization
Imports System.Windows.Media.Imaging

''' <summary>One theme: its name, light/dark mode, logo and colours (fully resolved, including basedOn).</summary>
Public Class ThemeDefinition
    ''' <summary>Name shown in the Theme dropdown and saved in the settings.</summary>
    Public Property Name As String = String.Empty

    ''' <summary>True for a light theme (Windows 11 then draws a light window border).</summary>
    Public Property IsLightMode As Boolean

    ''' <summary>Which logo to show: grey, olive, darkgrey, magenta or cyan (see ThemeManager.GetLogoSource).</summary>
    Public Property Logo As String = ThemeManager.LogoGrey

    ''' <summary>Colours this theme sets, by brush name without "Brush" (e.g. "TextPrimary").</summary>
    Public Property Colors As New Dictionary(Of String, Color)(StringComparer.OrdinalIgnoreCase)

    Public Overrides Function ToString() As String
        Return Name
    End Function
End Class

Public NotInheritable Class ThemeManager

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

#Region "Names and limits"

    ''' <summary>The built-in theme (the colours in DarkTheme.xaml), used if the chosen theme can't be found.</summary>
    Public Const DefaultThemeName As String = "Dark"

    ''' <summary>The theme a new installation starts with (built into Prelude, so always available).</summary>
    Public Const StartingThemeName As String = "Prelude"

    ''' <summary>Themes listed first in the dropdown, in this order; any others follow alphabetically.</summary>
    Private Shared ReadOnly PreferredThemeOrder As String() = {"Dark", "Light", "Prelude", "Cyber Magenta", "Electric Cyan", "Amber"}

    ''' <summary>
    ''' Themes that have been renamed, old name -> new name, so a saved choice still finds its theme.
    ''' "Custom" (an editable example in an earlier version) became the built-in "Amber", same colours.
    ''' </summary>
    Private Shared ReadOnly RenamedThemes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"Custom", "Amber"}
    }

    ''' <summary>Built-in logo choices (see GetLogoSource).</summary>
    Public Const LogoGrey As String = "grey"
    Public Const LogoOlive As String = "olive"
    Public Const LogoDarkGrey As String = "darkgrey"
    Public Const LogoMagenta As String = "magenta"
    Public Const LogoCyan As String = "cyan"

    ''' <summary>Images for the built-in logo choices (in Assets, compiled into Prelude).</summary>
    Private Shared ReadOnly BuiltInLogoUris As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {LogoGrey, "pack://application:,,,/Assets/app_logo.png"},
        {LogoOlive, "pack://application:,,,/Assets/app_logo_olive.png"},
        {LogoDarkGrey, "pack://application:,,,/Assets/app_logo_darkgrey.png"},
        {LogoMagenta, "pack://application:,,,/Assets/app_logo_magenta.png"},
        {LogoCyan, "pack://application:,,,/Assets/app_logo_cyan.png"}
    }

    ''' <summary>Every theme colour is a resource whose key ends with this.</summary>
    Private Const BrushKeySuffix As String = "Brush"

    ''' <summary>"mode" value that makes a theme light.</summary>
    Private Const LightModeName As String = "light"

    ''' <summary>A chain of basedOn themes longer than this is treated as a mistake (it is probably a loop).</summary>
    Private Const MaximumBasedOnDepth As Integer = 5

    ' Field names inside a theme file.
    Private Const NameField As String = "name"
    Private Const ModeField As String = "mode"
    Private Const LogoField As String = "logo"
    Private Const BasedOnField As String = "basedOn"
    Private Const ColorsField As String = "colors"

#End Region

    ''' <summary>The Dark theme's colours, read once from DarkTheme.xaml (the starting point for every theme).</summary>
    Private Shared darkThemeColors As Dictionary(Of String, Color)

    ''' <summary>Problems found the last time themes were loaded (bad colours, unknown names...), for the Server Log.</summary>
    Public Shared ReadOnly Property LastLoadProblems As New List(Of String)()

    ''' <summary>
    ''' Reads the themes built into Prelude and returns them ready to apply: Dark first, then Light,
    ''' Prelude, Cyber Magenta, Electric Cyan and Amber. Never empty (Dark is always there).
    ''' </summary>
    Public Shared Function LoadThemes() As List(Of ThemeDefinition)
        CaptureDarkThemeColors()
        LastLoadProblems.Clear()

        ' 1. Every theme built into Prelude.
        Dim rawThemes As New List(Of RawTheme)()
        For Each builtInFile In BuiltInFiles.BuiltInThemeFiles
            Dim raw = ReadBuiltInTheme(builtInFile)
            If raw IsNot Nothing Then rawThemes.Add(raw)
        Next

        ' 2. Only one theme per name (the first one wins) - guards against two files given the same "name".
        Dim uniqueRawThemes = rawThemes.GroupBy(Function(raw) raw.Name, StringComparer.OrdinalIgnoreCase).Select(Function(group) group.First()).ToList()

        ' 3. Resolve basedOn chains into complete themes.
        Dim themes = uniqueRawThemes.Select(Function(raw) Resolve(raw, uniqueRawThemes, 0)).ToList()

        ' 4. There must always be a "Dark" theme. Normally that is the built-in dark.json; only if it
        '    couldn't be read is one added here - with no colours of its own, so Apply gives it
        '    DarkTheme.xaml's colours.
        If Not themes.Any(Function(theme) String.Equals(theme.Name, DefaultThemeName, StringComparison.OrdinalIgnoreCase)) Then
            themes.Add(New ThemeDefinition With {.Name = DefaultThemeName})
        End If

        Return themes.OrderBy(Function(theme) GetSortPosition(theme.Name)).ThenBy(Function(theme) theme.Name, StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    ''' <summary>
    ''' Applies a theme: every colour resource is replaced with the theme's colour, or the Dark theme's
    ''' colour if the theme doesn't set it (so switching back to Dark always fully restores it).
    ''' </summary>
    Public Shared Sub Apply(theme As ThemeDefinition, appResources As ResourceDictionary)
        CaptureDarkThemeColors()
        For Each darkColor In darkThemeColors
            Dim themeColor As Color = Nothing
            Dim finalColor = If(theme.Colors.TryGetValue(darkColor.Key, themeColor), themeColor, darkColor.Value)
            Dim brush As New SolidColorBrush(finalColor)
            ' Frozen brushes are faster and can be shared safely.
            brush.Freeze()
            ' Top-level application resources win over the merged DarkTheme.xaml, so this overrides it.
            appResources(darkColor.Key & BrushKeySuffix) = brush
        Next
    End Sub

    ''' <summary>The logo image for a theme (the grey logo if the theme names one Prelude doesn't have).</summary>
    Public Shared Function GetLogoSource(theme As ThemeDefinition) As ImageSource
        Dim logoName = If(theme.Logo, LogoGrey)
        Dim logoUri As String = Nothing
        If Not BuiltInLogoUris.TryGetValue(logoName, logoUri) Then
            LastLoadProblems.Add("Theme '" & theme.Name & "': there is no logo called '" & logoName & "', so the grey one is shown.")
            logoUri = BuiltInLogoUris(LogoGrey)
        End If
        Return New BitmapImage(New Uri(logoUri))
    End Function

    ''' <summary>
    ''' The theme with this name from a list (following RenamedThemes for an old saved name), or the
    ''' Dark theme if it isn't there.
    ''' </summary>
    Public Shared Function FindTheme(themes As List(Of ThemeDefinition), themeName As String) As ThemeDefinition
        Dim renamedTo As String = Nothing
        If themeName IsNot Nothing AndAlso RenamedThemes.TryGetValue(themeName, renamedTo) Then themeName = renamedTo

        Return If(themes.FirstOrDefault(Function(theme) String.Equals(theme.Name, themeName, StringComparison.OrdinalIgnoreCase)),
                  themes.First(Function(theme) String.Equals(theme.Name, DefaultThemeName, StringComparison.OrdinalIgnoreCase)))
    End Function

#Region "Reading the built-in theme files"

    ''' <summary>A theme exactly as written in its file, before basedOn is resolved.</summary>
    Private Class RawTheme
        Public Name As String
        Public Mode As String
        Public Logo As String
        Public BasedOn As String
        Public Colors As New Dictionary(Of String, Color)(StringComparer.OrdinalIgnoreCase)
    End Class

    ''' <summary>Reads one of the themes built into Prelude. Returns Nothing (and notes the problem) if it can't be read.</summary>
    Private Shared Function ReadBuiltInTheme(builtInFile As String) As RawTheme
        Dim jsonText As String
        Try
            jsonText = BuiltInFiles.ReadText(builtInFile)
        Catch ex As IOException
            LastLoadProblems.Add("Built-in theme '" & builtInFile & "' was skipped: " & ex.Message)
            Return Nothing
        End Try
        Return ParseTheme(jsonText, "Built-in theme '" & builtInFile & "'", Path.GetFileNameWithoutExtension(builtInFile))
    End Function

    ''' <summary>
    ''' Understands the JSON text of one theme. Returns Nothing (and notes the problem) if it isn't valid.
    ''' sourceDescription names the theme in problem messages; fallbackName is used when it has no "name".
    ''' </summary>
    Private Shared Function ParseTheme(jsonText As String, sourceDescription As String, fallbackName As String) As RawTheme
        Dim fields As Dictionary(Of String, Object)
        Try
            fields = TryCast(New JavaScriptSerializer().DeserializeObject(jsonText), Dictionary(Of String, Object))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            LastLoadProblems.Add(sourceDescription & " was skipped: it isn't valid JSON (" & ex.Message & ").")
            Return Nothing
        End Try
        If fields Is Nothing Then
            LastLoadProblems.Add(sourceDescription & " was skipped: it should be a JSON object { ... }.")
            Return Nothing
        End If

        Dim raw As New RawTheme With {
            .Name = ReadText(fields, NameField, fallbackName),
            .Mode = ReadText(fields, ModeField, Nothing),
            .Logo = ReadText(fields, LogoField, Nothing),
            .BasedOn = ReadText(fields, BasedOnField, Nothing)
        }

        ' Colours: each must be a known colour name and a readable colour value.
        Dim colorFields = TryCast(ReadValue(fields, ColorsField), Dictionary(Of String, Object))
        If colorFields IsNot Nothing Then
            For Each colorField In colorFields
                Dim key = colorField.Key
                If key.EndsWith(BrushKeySuffix, StringComparison.OrdinalIgnoreCase) Then key = key.Substring(0, key.Length - BrushKeySuffix.Length)
                If Not darkThemeColors.ContainsKey(key) Then
                    ' Not every key is a colour (e.g. notes); only report text that looks like a colour.
                    If Not key.StartsWith("_", StringComparison.Ordinal) Then
                        LastLoadProblems.Add("Theme '" & raw.Name & "': '" & colorField.Key & "' isn't a colour Prelude uses (dark.json lists them all).")
                    End If
                    Continue For
                End If

                Dim parsedColor As Color
                If TryParseColor(TryCast(colorField.Value, String), parsedColor) Then
                    raw.Colors(key) = parsedColor
                Else
                    LastLoadProblems.Add("Theme '" & raw.Name & "': '" & colorField.Key & "' has a colour Prelude can't read: " & Convert.ToString(colorField.Value))
                End If
            Next
        End If
        Return raw
    End Function

    ''' <summary>Builds a complete theme: its basedOn theme's settings (recursively), then its own on top.</summary>
    Private Shared Function Resolve(raw As RawTheme, allThemes As List(Of RawTheme), depth As Integer) As ThemeDefinition
        Dim resolved As New ThemeDefinition With {.Name = raw.Name}

        ' Start from the basedOn theme, if there is one. (No basedOn, or basedOn the built-in Dark,
        ' simply means starting from the Dark colours, which Apply fills in for anything not set.)
        If Not String.IsNullOrEmpty(raw.BasedOn) Then
            Dim parent = allThemes.FirstOrDefault(Function(other) String.Equals(other.Name, raw.BasedOn, StringComparison.OrdinalIgnoreCase))
            If parent Is Nothing Then
                If Not String.Equals(raw.BasedOn, DefaultThemeName, StringComparison.OrdinalIgnoreCase) Then
                    LastLoadProblems.Add("Theme '" & raw.Name & "': basedOn '" & raw.BasedOn & "' wasn't found, so it starts from Dark.")
                End If
            ElseIf depth >= MaximumBasedOnDepth OrElse parent Is raw Then
                LastLoadProblems.Add("Theme '" & raw.Name & "': basedOn goes round in a loop, so it starts from Dark.")
            Else
                Dim parentTheme = Resolve(parent, allThemes, depth + 1)
                resolved.IsLightMode = parentTheme.IsLightMode
                resolved.Logo = parentTheme.Logo
                For Each parentColor In parentTheme.Colors
                    resolved.Colors(parentColor.Key) = parentColor.Value
                Next
            End If
        End If

        ' Then this theme's own settings on top.
        If Not String.IsNullOrEmpty(raw.Mode) Then resolved.IsLightMode = String.Equals(raw.Mode, LightModeName, StringComparison.OrdinalIgnoreCase)
        If Not String.IsNullOrEmpty(raw.Logo) Then resolved.Logo = raw.Logo
        For Each ownColor In raw.Colors
            resolved.Colors(ownColor.Key) = ownColor.Value
        Next
        Return resolved
    End Function

    ''' <summary>Reads #RGB / #RRGGBB / #AARRGGBB or a named colour. Returns False if it isn't a colour.</summary>
    Private Shared Function TryParseColor(text As String, ByRef parsedColor As Color) As Boolean
        If String.IsNullOrWhiteSpace(text) Then Return False
        Try
            parsedColor = CType(ColorConverter.ConvertFromString(text.Trim()), Color)
            Return True
        Catch ex As Exception When TypeOf ex Is FormatException OrElse TypeOf ex Is NotSupportedException
            Return False
        End Try
    End Function

    ''' <summary>A field's value, matching its name in any letter case (Nothing if absent).</summary>
    Private Shared Function ReadValue(fields As Dictionary(Of String, Object), fieldName As String) As Object
        Dim match = fields.FirstOrDefault(Function(field) String.Equals(field.Key, fieldName, StringComparison.OrdinalIgnoreCase))
        Return match.Value
    End Function

    ''' <summary>A text field's value, or the fallback if it is missing or empty.</summary>
    Private Shared Function ReadText(fields As Dictionary(Of String, Object), fieldName As String, fallback As String) As String
        Dim text = TryCast(ReadValue(fields, fieldName), String)
        Return If(String.IsNullOrWhiteSpace(text), fallback, text.Trim())
    End Function

#End Region

#Region "Helpers"

    ''' <summary>Reads the Dark theme's colours from DarkTheme.xaml once (before any theme is applied).</summary>
    Private Shared Sub CaptureDarkThemeColors()
        If darkThemeColors IsNot Nothing Then Return
        darkThemeColors = New Dictionary(Of String, Color)(StringComparer.OrdinalIgnoreCase)

        ' Only the merged dictionaries (DarkTheme.xaml) - the top level holds the applied theme's colours.
        For Each themeDictionary In Application.Current.Resources.MergedDictionaries
            For Each key In themeDictionary.Keys.OfType(Of String)()
                Dim brush = TryCast(themeDictionary(key), SolidColorBrush)
                If brush IsNot Nothing AndAlso key.EndsWith(BrushKeySuffix, StringComparison.Ordinal) Then
                    darkThemeColors(key.Substring(0, key.Length - BrushKeySuffix.Length)) = brush.Color
                End If
            Next
        Next
    End Sub

    ''' <summary>Dark, Light, Prelude, Cyber Magenta, Electric Cyan, Amber first (in that order), anything else after.</summary>
    Private Shared Function GetSortPosition(themeName As String) As Integer
        Dim position = Array.FindIndex(PreferredThemeOrder, Function(preferred) String.Equals(preferred, themeName, StringComparison.OrdinalIgnoreCase))
        Return If(position < 0, PreferredThemeOrder.Length, position)
    End Function

#End Region

End Class
