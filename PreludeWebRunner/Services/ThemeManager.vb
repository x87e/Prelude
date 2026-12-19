' =====================================================================
'  ThemeManager.vb
'  ---------------------------------------------------------------------
'  Colour themes. Every colour in Prelude is a named "brush" in
'  Themes\DarkTheme.xaml (e.g. TextPrimaryBrush, RunButtonBorderBrush),
'  and every control uses them as DynamicResource - so replacing a brush
'  re-colours the whole app instantly, without a restart.
'
'  Built-in themes are JSON files compiled into the .exe as resources
'  (Themes\*.json - see BuiltInFiles): Dark, Light, Prelude,
'  Cyber Magenta, Electric Cyan and Amber.
'
'  In addition, Prelude offers a "Custom" option in the Theme menu and
'  reads any user-defined themes from "app_themes.json" in the
'  application folder (if that file exists). Prelude never creates
'  app_themes.json automatically - it only creates a commented template
'  when the user selects "Custom" and confirms.
'
'  Each theme looks like this:
'
'    {
'      "name":    "YellowTheme",        shown in the Theme dropdown
'      "mode":    "dark",               "dark" or "light": the Windows 11 window border colour
'      "logo":    "grey",               grey, olive, darkgrey, magenta or cyan
'      "basedOn": "Dark",               optional: start from another theme's colours
'      "colors":  { "PageTitle": "#FFD54F", "RunButtonBorder": "#FFD54F", ... }
'    }
'
'  Colour names are the brush names without "Brush" (Themes\dark.json
'  lists them all). Values can be #RGB, #RRGGBB, #AARRGGBB (AA = opacity),
'  a standard colour name such as "white" or "gold", or "" (empty) to
'  keep the basedOn / Dark colour.
' =====================================================================

Imports System.IO
Imports System.Text
Imports System.Web.Script.Serialization
Imports System.Windows.Media.Imaging

''' <summary>One theme: its name, light/dark mode, logo and colours (fully resolved, including basedOn).</summary>
Public Class ThemeDefinition
    ''' <summary>Name shown in the Theme dropdown and saved in app_config.json.</summary>
    Public Property Name As String = String.Empty

    ''' <summary>True for a light theme (Windows 11 then draws a light window border).</summary>
    Public Property IsLightMode As Boolean

    ''' <summary>Which logo to show: grey, olive, darkgrey, magenta or cyan (see ThemeManager.GetLogoSource).</summary>
    Public Property Logo As String = ThemeManager.LogoGrey

    ''' <summary>True if this theme was loaded from app_themes.json next to the .exe.</summary>
    Public Property IsFromCustomFile As Boolean

    ''' <summary>True for the built-in "Custom" menu entry before app_themes.json has been created.</summary>
    Public Property IsCustomPlaceholder As Boolean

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

    ''' <summary>Name of the editable custom theme entry shown in the Theme dropdown.</summary>
    Public Const CustomThemeName As String = "Custom"

    ''' <summary>Themes listed first in the dropdown, in this order; any extra custom themes follow alphabetically.</summary>
    Private Shared ReadOnly PreferredThemeOrder As String() = {
        "Dark", "Light", "Prelude", "Cyber Magenta", "Electric Cyan", "Amber", CustomThemeName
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
    Private Const ThemesArrayField As String = "themes"
    Private Const NameField As String = "name"
    Private Const ModeField As String = "mode"
    Private Const LogoField As String = "logo"
    Private Const BasedOnField As String = "basedOn"
    Private Const ColorsField As String = "colors"

#End Region

    ''' <summary>The Dark theme's colours, read once from DarkTheme.xaml (the starting point for every theme).</summary>
    Private Shared darkThemeColors As Dictionary(Of String, Color)

    ''' <summary>Built-in themes parsed once from the .exe resources (they never change while Prelude runs).</summary>
    Private Shared cachedBuiltInRawThemes As List(Of RawTheme)
    Private Shared cachedBuiltInProblems As List(Of String)
    Private Shared builtInThemeNames As HashSet(Of String)

    ''' <summary>Last resolved theme list (built-in + app_themes.json) and the file stamp it was built from.</summary>
    Private Shared cachedThemes As List(Of ThemeDefinition)
    Private Shared cachedCustomFileExisted As Boolean
    Private Shared cachedCustomFileWriteUtc As DateTime = DateTime.MinValue
    Private Shared cachedCustomFileLength As Long = -1

    ''' <summary>True when the active theme is a light theme (used by dialogs for their Windows 11 frame).</summary>
    Public Shared Property ActiveIsLightMode As Boolean

    ''' <summary>Current interface scale multiplier (1.0 = 100%), shared so dialogs scale to match the main window.</summary>
    Public Shared Property ActiveUiScaleFactor As Double = 1.0

    ''' <summary>Problems found the last time themes were loaded (bad colours, unknown names...), for the Server Log.</summary>
    Public Shared ReadOnly Property LastLoadProblems As New List(Of String)()

    ''' <summary>True if app_themes.json currently exists in Prelude's folder.</summary>
    Public Shared Function CustomThemesFileExists() As Boolean
        Return File.Exists(AppPaths.CustomThemesFile)
    End Function

    ''' <summary>True if app_themes.json was created, edited or deleted since LoadThemes last ran.</summary>
    Public Shared Function HasCustomThemesFileChanged() As Boolean
        If cachedThemes Is Nothing Then Return True
        Dim exists As Boolean = False
        Dim writeUtc As DateTime = DateTime.MinValue
        Dim length As Long = -1
        ReadCustomFileStamp(exists, writeUtc, length)
        Return exists <> cachedCustomFileExisted OrElse
               writeUtc <> cachedCustomFileWriteUtc OrElse
               length <> cachedCustomFileLength
    End Function

    ''' <summary>
    ''' Returns all available themes: the 6 built-in themes compiled into Prelude, "Custom", and any
    ''' additional themes defined in app_themes.json (when present). Re-reads app_themes.json automatically
    ''' whenever it changes on disk, while keeping the built-in resources cached.
    ''' </summary>
    Public Shared Function LoadThemes(Optional forceReload As Boolean = False) As List(Of ThemeDefinition)
        If Not forceReload AndAlso cachedThemes IsNot Nothing AndAlso Not HasCustomThemesFileChanged() Then
            Return cachedThemes
        End If

        CaptureDarkThemeColors()
        EnsureBuiltInThemesLoaded()

        LastLoadProblems.Clear()
        LastLoadProblems.AddRange(cachedBuiltInProblems)

        Dim combinedRaw As New List(Of RawTheme)(cachedBuiltInRawThemes)

        ' Record the current file state before reading app_themes.json.
        Dim customExists As Boolean = False
        Dim customWriteUtc As DateTime = DateTime.MinValue
        Dim customLength As Long = -1
        ReadCustomFileStamp(customExists, customWriteUtc, customLength)

        If customExists Then
            Dim customRawThemes = ReadCustomThemesFile(AppPaths.CustomThemesFile)
            Dim seenCustomNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each raw In customRawThemes
                If builtInThemeNames.Contains(raw.Name) Then
                    LastLoadProblems.Add("app_themes.json: '" & raw.Name & "' was skipped because it is a built-in theme name. Choose a different name.")
                    Continue For
                End If
                If Not seenCustomNames.Add(raw.Name) Then
                    LastLoadProblems.Add("app_themes.json: duplicate theme name '" & raw.Name & "' was skipped (only the first one is used).")
                    Continue For
                End If
                combinedRaw.Add(raw)
            Next
        End If

        ' Resolve basedOn chains into complete themes.
        Dim themes = combinedRaw.Select(Function(raw) Resolve(raw, combinedRaw, 0)).ToList()

        ' There must always be a "Dark" theme.
        If Not themes.Any(Function(theme) String.Equals(theme.Name, DefaultThemeName, StringComparison.OrdinalIgnoreCase)) Then
            themes.Add(New ThemeDefinition With {.Name = DefaultThemeName})
        End If

        ' Always offer "Custom" in the Theme dropdown:
        '   - if app_themes.json exists and defines "Custom", that theme is already in the list;
        '   - if app_themes.json exists without a "Custom" entry (e.g. renamed), keep a Dark-based fallback;
        '   - if app_themes.json does not exist yet, mark it as a placeholder so selecting it prompts to create the file.
        If Not themes.Any(Function(theme) String.Equals(theme.Name, CustomThemeName, StringComparison.OrdinalIgnoreCase)) Then
            themes.Add(New ThemeDefinition With {
                .Name = CustomThemeName,
                .IsCustomPlaceholder = Not customExists
            })
        End If

        cachedCustomFileExisted = customExists
        cachedCustomFileWriteUtc = customWriteUtc
        cachedCustomFileLength = customLength
        cachedThemes = themes.OrderBy(Function(theme) GetSortPosition(theme.Name)).ThenBy(Function(theme) theme.Name, StringComparer.OrdinalIgnoreCase).ToList()
        Return cachedThemes
    End Function

    ''' <summary>
    ''' Applies a theme: every colour resource is replaced with the theme's colour, or the Dark theme's
    ''' colour if the theme doesn't set it (so switching back to Dark always fully restores it).
    ''' </summary>
    Public Shared Sub Apply(theme As ThemeDefinition, appResources As ResourceDictionary)
        CaptureDarkThemeColors()
        ActiveIsLightMode = theme.IsLightMode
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
    ''' Finds the theme with this name in the list, or falls back to Dark if it isn't available
    ''' (for example, if a custom theme was saved on a previous run and app_themes.json was later removed).
    ''' </summary>
    Public Shared Function FindTheme(themes As List(Of ThemeDefinition), themeName As String, Optional allowCustomPlaceholder As Boolean = False) As ThemeDefinition
        Dim match = themes.FirstOrDefault(Function(theme) String.Equals(theme.Name, themeName, StringComparison.OrdinalIgnoreCase))
        If match IsNot Nothing AndAlso (allowCustomPlaceholder OrElse Not match.IsCustomPlaceholder) Then
            Return match
        End If
        Return themes.First(Function(theme) String.Equals(theme.Name, DefaultThemeName, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>
    ''' Creates the commented template "app_themes.json" in Prelude's application folder so the user can
    ''' customise the "Custom" theme and add extra themes of their own.
    ''' </summary>
    Public Shared Sub CreateCustomThemesTemplateFile()
        Dim folder = Path.GetDirectoryName(AppPaths.CustomThemesFile)
        If Not String.IsNullOrEmpty(folder) Then Directory.CreateDirectory(folder)
        File.WriteAllText(AppPaths.CustomThemesFile, BuildCustomThemesTemplateText(), New UTF8Encoding(False))
    End Sub

#Region "Reading built-in and custom theme files"

    ''' <summary>A theme exactly as written in its file, before basedOn is resolved.</summary>
    Private Class RawTheme
        Public Name As String
        Public Mode As String
        Public Logo As String
        Public BasedOn As String
        Public IsFromCustomFile As Boolean
        Public Colors As New Dictionary(Of String, Color)(StringComparer.OrdinalIgnoreCase)
    End Class

    ''' <summary>Reads and caches the built-in themes compiled into Prelude once.</summary>
    Private Shared Sub EnsureBuiltInThemesLoaded()
        If cachedBuiltInRawThemes IsNot Nothing Then Return

        Dim rawThemes As New List(Of RawTheme)()
        Dim problems As New List(Of String)()

        For Each builtInFile In BuiltInFiles.BuiltInThemeFiles
            Dim raw = ReadBuiltInTheme(builtInFile, problems)
            If raw IsNot Nothing Then rawThemes.Add(raw)
        Next

        ' Only one built-in theme per name (the first one wins).
        cachedBuiltInRawThemes = rawThemes.GroupBy(Function(raw) raw.Name, StringComparer.OrdinalIgnoreCase).Select(Function(group) group.First()).ToList()
        cachedBuiltInProblems = problems
        builtInThemeNames = New HashSet(Of String)(cachedBuiltInRawThemes.Select(Function(raw) raw.Name), StringComparer.OrdinalIgnoreCase)
        builtInThemeNames.Add(DefaultThemeName)
    End Sub

    ''' <summary>Reads one of the themes built into Prelude. Returns Nothing (and notes the problem) if it can't be read.</summary>
    Private Shared Function ReadBuiltInTheme(builtInFile As String, problems As List(Of String)) As RawTheme
        Dim jsonText As String
        Try
            jsonText = BuiltInFiles.ReadText(builtInFile)
        Catch ex As IOException
            problems.Add("Built-in theme '" & builtInFile & "' was skipped: " & ex.Message)
            Return Nothing
        End Try

        Dim fields As Dictionary(Of String, Object)
        Try
            fields = TryCast(New JavaScriptSerializer() With {.MaxJsonLength = Integer.MaxValue}.DeserializeObject(jsonText), Dictionary(Of String, Object))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            problems.Add("Built-in theme '" & builtInFile & "' was skipped: it isn't valid JSON (" & ex.Message & ").")
            Return Nothing
        End Try
        If fields Is Nothing Then
            problems.Add("Built-in theme '" & builtInFile & "' was skipped: it should be a JSON object { ... }.")
            Return Nothing
        End If

        Return ParseThemeObject(fields, "Built-in theme '" & builtInFile & "'", Path.GetFileNameWithoutExtension(builtInFile), isFromCustomFile:=False, problems:=problems)
    End Function

    ''' <summary>
    ''' Reads user-defined themes from app_themes.json (supports // and /* */ comments and trailing commas).
    ''' Accepts { "themes": [ ... ] }, a single theme object { "name": ..., "colors": ... }, or a root array [ ... ].
    ''' </summary>
    Private Shared Function ReadCustomThemesFile(filePath As String) As List(Of RawTheme)
        Dim jsonText As String
        Try
            jsonText = File.ReadAllText(filePath, Encoding.UTF8)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is System.Security.SecurityException
            LastLoadProblems.Add("app_themes.json couldn't be read: " & ex.Message)
            Return New List(Of RawTheme)()
        End Try

        Return ParseCustomThemesJson(jsonText, LastLoadProblems)
    End Function

    ''' <summary>Parses the JSON text of app_themes.json (with comments and trailing commas allowed) into RawTheme entries.</summary>
    Private Shared Function ParseCustomThemesJson(jsonText As String, problems As List(Of String)) As List(Of RawTheme)
        Dim result As New List(Of RawTheme)()
        Dim cleanedJson = StripJsonCommentsAndTrailingCommas(jsonText)
        If String.IsNullOrWhiteSpace(cleanedJson) Then
            problems.Add("app_themes.json is empty.")
            Return result
        End If

        Dim root As Object
        Try
            root = New JavaScriptSerializer() With {.MaxJsonLength = Integer.MaxValue}.DeserializeObject(cleanedJson)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            problems.Add("app_themes.json couldn't be read: it isn't valid JSON (" & ex.Message & ").")
            Return result
        End Try

        Dim rootObject = TryCast(root, Dictionary(Of String, Object))
        If rootObject IsNot Nothing Then
            Dim themesValue = ReadValue(rootObject, ThemesArrayField)
            Dim themeItems = TryCast(themesValue, Object())
            If themeItems IsNot Nothing Then
                ParseThemeArray(themeItems, result, problems)
                Return result
            End If

            ' Single theme object at the top level.
            Dim singleTheme = ParseThemeObject(rootObject, "app_themes.json", CustomThemeName, isFromCustomFile:=True, problems:=problems)
            If singleTheme IsNot Nothing Then result.Add(singleTheme)
            Return result
        End If

        Dim rootArray = TryCast(root, Object())
        If rootArray IsNot Nothing Then
            ParseThemeArray(rootArray, result, problems)
            Return result
        End If

        problems.Add("app_themes.json couldn't be read: expected { ""themes"": [ ... ] } or a theme object.")
        Return result
    End Function

    ''' <summary>Parses each item in a "themes" JSON array.</summary>
    Private Shared Sub ParseThemeArray(items As Object(), results As List(Of RawTheme), problems As List(Of String))
        For index = 0 To items.Length - 1
            Dim itemFields = TryCast(items(index), Dictionary(Of String, Object))
            If itemFields Is Nothing Then
                problems.Add("app_themes.json: entry #" & (index + 1).ToString(Globalization.CultureInfo.InvariantCulture) & " was skipped because it isn't a JSON object { ... }.")
                Continue For
            End If

            Dim fallbackName = If(index = 0, CustomThemeName, CustomThemeName & " " & (index + 1).ToString(Globalization.CultureInfo.InvariantCulture))
            Dim parsed = ParseThemeObject(itemFields, "app_themes.json entry #" & (index + 1).ToString(Globalization.CultureInfo.InvariantCulture),
                                          fallbackName, isFromCustomFile:=True, problems:=problems)
            If parsed IsNot Nothing Then results.Add(parsed)
        Next
    End Sub

    ''' <summary>Converts one parsed JSON object into a RawTheme, validating colour names and values.</summary>
    Private Shared Function ParseThemeObject(fields As Dictionary(Of String, Object), sourceDescription As String,
                                             fallbackName As String, isFromCustomFile As Boolean,
                                             problems As List(Of String)) As RawTheme
        Dim raw As New RawTheme With {
            .Name = ReadText(fields, NameField, fallbackName),
            .Mode = ReadText(fields, ModeField, Nothing),
            .Logo = ReadText(fields, LogoField, Nothing),
            .BasedOn = ReadText(fields, BasedOnField, Nothing),
            .IsFromCustomFile = isFromCustomFile
        }

        ' Colours: each must be a known colour name and a readable colour value.
        ' Empty string "" is allowed in custom themes as a placeholder ("keep the basedOn / Dark colour").
        Dim colorFields = TryCast(ReadValue(fields, ColorsField), Dictionary(Of String, Object))
        If colorFields IsNot Nothing Then
            For Each colorField In colorFields
                Dim key = colorField.Key
                If key.EndsWith(BrushKeySuffix, StringComparison.OrdinalIgnoreCase) Then key = key.Substring(0, key.Length - BrushKeySuffix.Length)
                If darkThemeColors IsNot Nothing AndAlso darkThemeColors.Count > 0 AndAlso Not darkThemeColors.ContainsKey(key) Then
                    ' Ignore keys starting with "_" (e.g. user notes/section labels).
                    If Not key.StartsWith("_", StringComparison.Ordinal) Then
                        problems.Add("Theme '" & raw.Name & "' (" & sourceDescription & "): '" & colorField.Key & "' isn't a colour Prelude uses.")
                    End If
                    Continue For
                End If

                Dim valueText = TryCast(colorField.Value, String)
                If isFromCustomFile AndAlso valueText IsNot Nothing AndAlso String.IsNullOrWhiteSpace(valueText) Then
                    ' Placeholder left blank -> inherit from basedOn / Dark without warning.
                    Continue For
                End If

                Dim parsedColor As Color
                If TryParseColor(valueText, parsedColor) Then
                    raw.Colors(key) = parsedColor
                Else
                    problems.Add("Theme '" & raw.Name & "': '" & colorField.Key & "' has a colour Prelude can't read: " & Convert.ToString(colorField.Value))
                End If
            Next
        End If
        Return raw
    End Function

    ''' <summary>Builds a complete theme: its basedOn theme's settings (recursively), then its own on top.</summary>
    Private Shared Function Resolve(raw As RawTheme, allThemes As List(Of RawTheme), depth As Integer) As ThemeDefinition
        Dim resolved As New ThemeDefinition With {
            .Name = raw.Name,
            .IsFromCustomFile = raw.IsFromCustomFile
        }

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

    ''' <summary>
    ''' Strips // line comments, /* block comments */, and trailing commas before } or ] from JSON text,
    ''' while leaving characters inside string literals ("...") untouched.
    ''' </summary>
    Friend Shared Function StripJsonCommentsAndTrailingCommas(jsonText As String) As String
        If String.IsNullOrEmpty(jsonText) Then Return String.Empty

        ' Pass 1: strip // and /* */ comments outside strings.
        Dim withoutComments As New StringBuilder(jsonText.Length)
        Dim inString As Boolean = False
        Dim escaped As Boolean = False
        Dim i As Integer = 0
        While i < jsonText.Length
            Dim ch = jsonText(i)

            If inString Then
                withoutComments.Append(ch)
                If escaped Then
                    escaped = False
                ElseIf ch = "\"c Then
                    escaped = True
                ElseIf ch = """"c Then
                    inString = False
                End If
                i += 1
                Continue While
            End If

            If ch = """"c Then
                inString = True
                withoutComments.Append(ch)
                i += 1
                Continue While
            End If

            ' Line comment: // ...
            If ch = "/"c AndAlso i + 1 < jsonText.Length AndAlso jsonText(i + 1) = "/"c Then
                i += 2
                While i < jsonText.Length AndAlso jsonText(i) <> ControlChars.Lf AndAlso jsonText(i) <> ControlChars.Cr
                    i += 1
                End While
                Continue While
            End If

            ' Block comment: /* ... */
            If ch = "/"c AndAlso i + 1 < jsonText.Length AndAlso jsonText(i + 1) = "*"c Then
                i += 2
                While i + 1 < jsonText.Length AndAlso Not (jsonText(i) = "*"c AndAlso jsonText(i + 1) = "/"c)
                    If jsonText(i) = ControlChars.Lf Then withoutComments.Append(ControlChars.Lf)
                    i += 1
                End While
                i = Math.Min(jsonText.Length, i + 2)
                Continue While
            End If

            withoutComments.Append(ch)
            i += 1
        End While

        ' Pass 2: remove trailing commas before } or ] outside strings.
        Dim text = withoutComments.ToString()
        Dim cleaned As New StringBuilder(text.Length)
        inString = False
        escaped = False
        For index = 0 To text.Length - 1
            Dim ch = text(index)
            If inString Then
                cleaned.Append(ch)
                If escaped Then
                    escaped = False
                ElseIf ch = "\"c Then
                    escaped = True
                ElseIf ch = """"c Then
                    inString = False
                End If
                Continue For
            End If

            If ch = """"c Then
                inString = True
                cleaned.Append(ch)
                Continue For
            End If

            If ch = ","c Then
                Dim lookAhead = index + 1
                While lookAhead < text.Length AndAlso Char.IsWhiteSpace(text(lookAhead))
                    lookAhead += 1
                End While
                If lookAhead < text.Length AndAlso (text(lookAhead) = "}"c OrElse text(lookAhead) = "]"c) Then
                    Continue For
                End If
            End If

            cleaned.Append(ch)
        Next

        Return cleaned.ToString()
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

#Region "Custom themes template (app_themes.json)"

    ''' <summary>Builds the commented template written when the user first creates app_themes.json.</summary>
    Friend Shared Function BuildCustomThemesTemplateText() As String
        Dim sb As New StringBuilder()
        sb.AppendLine("// ===========================================================================")
        sb.AppendLine("//  Prelude Custom Themes (app_themes.json)")
        sb.AppendLine("// ===========================================================================")
        sb.AppendLine("//")
        sb.AppendLine("//  HOW TO USE THIS FILE")
        sb.AppendLine("//  --------------------")
        sb.AppendLine("//  1. Edit the ""Custom"" theme below, or add more theme objects inside the")
        sb.AppendLine("//     ""themes"" array (for example, ""YellowTheme"" - see the commented example")
        sb.AppendLine("//     at the bottom of this file).")
        sb.AppendLine("//  2. Save this file, then open Prelude's Theme dropdown (Application >")
        sb.AppendLine("//     Appearance > Theme) or select your theme - Prelude reloads this file")
        sb.AppendLine("//     and applies your changes straight away without a restart.")
        sb.AppendLine("//  3. On future start-ups, Prelude automatically adds every theme in this")
        sb.AppendLine("//     file to the Theme menu (and selects it if it was active on last run).")
        sb.AppendLine("//")
        sb.AppendLine("//  THEME OPTIONS")
        sb.AppendLine("//  -------------")
        sb.AppendLine("//    ""name""    : Name shown in the Theme dropdown (must not match a built-in")
        sb.AppendLine("//                theme name: Dark, Light, Prelude, Cyber Magenta, Electric Cyan, Amber).")
        sb.AppendLine("//    ""basedOn"" : Optional base theme to inherit unset colours from")
        sb.AppendLine("//                (""Dark"", ""Light"", ""Prelude"", ""Cyber Magenta"", ""Electric Cyan"", ""Amber"").")
        sb.AppendLine("//    ""mode""    : ""dark"" or ""light"" (controls Windows 11 window border and tray menu).")
        sb.AppendLine("//    ""logo""    : Built-in llama logo colour: ""grey"", ""olive"", ""darkgrey"", ""magenta"", ""cyan"".")
        sb.AppendLine("//    ""colors""  : Colour overrides. Leave a value as """" (empty) to keep the basedOn colour.")
        sb.AppendLine("//")
        sb.AppendLine("//  COLOUR FORMATS")
        sb.AppendLine("//  --------------")
        sb.AppendLine("//    #RGB        e.g. ""#F80""")
        sb.AppendLine("//    #RRGGBB     e.g. ""#FFB454""")
        sb.AppendLine("//    #AARRGGBB   e.g. ""#29FFB454"" (AA = opacity: 00 transparent .. FF solid)")
        sb.AppendLine("//    Named       e.g. ""white"", ""gold"", ""orange"", ""deepskyblue""")
        sb.AppendLine("//")
        sb.AppendLine("//  ELEMENT / CONTROL QUICK GUIDE")
        sb.AppendLine("//  -----------------------------")
        sb.AppendLine("//    Window & title bar   : TitleBarTint, MainPanelTint, FallbackWindowBackground,")
        sb.AppendLine("//                           WindowOutline, CaptionButtonHover/Pressed, CaptionCloseHover/Pressed")
        sb.AppendLine("//    Headings & text      : PageTitle, SettingLabel, TextPrimary, TextSecondary,")
        sb.AppendLine("//                           TextDescription, TextMuted, IconForeground, LogText")
        sb.AppendLine("//    Run / Stop button    : RunButtonBackground/HoverBackground/PressedBackground,")
        sb.AppendLine("//                           RunButtonBorder/HoverBorder, RunButtonForeground, RunButtonIcon")
        sb.AppendLine("//    Web / Broadcast on   : ToggleActiveBackground/HoverBackground,")
        sb.AppendLine("//                           ToggleActiveBorder, ToggleActiveForeground")
        sb.AppendLine("//    Buttons & inputs     : ControlBackground/HoverBackground/PressedBackground,")
        sb.AppendLine("//                           ControlBorder/HoverBorder, TextInputFocusBorder, TextSelection, FocusRing")
        sb.AppendLine("//    Dropdowns            : DropDownBackground, DropDownItemHover, DropDownItemSelected")
        sb.AppendLine("//    Advanced Settings    : AdvancedSettingsBackground/HoverBackground/PressedBackground, ToolbarSeparator")
        sb.AppendLine("//    Navigation rail      : NavRailBackground, NavRailBorder, NavRailDismissLayer,")
        sb.AppendLine("//                           NavItemHover, NavItemSelected, NavItemIndicator")
        sb.AppendLine("//    Settings cards       : SettingsGroupBackground, SettingsGroupBorder")
        sb.AppendLine("//    Switches & segments  : ToggleOffTrack, ToggleOffKnob, ToggleOnTrack, ToggleOnKnob, SegmentSelected")
        sb.AppendLine("//    Scrollbars & progress: ScrollThumb, ScrollThumbHover, ProgressTrack, ProgressFill")
        sb.AppendLine("//    Dialogs              : DialogBackground")
        sb.AppendLine("//")
        sb.AppendLine("//  Note: // line comments, /* block comments */ and trailing commas are allowed.")
        sb.AppendLine("// ===========================================================================")
        sb.AppendLine("{")
        sb.AppendLine("  ""themes"": [")
        sb.AppendLine("    {")
        sb.AppendLine("      ""name"": ""Custom"",")
        sb.AppendLine("      ""basedOn"": ""Dark"",")
        sb.AppendLine("      ""mode"": ""dark"",")
        sb.AppendLine("      ""logo"": ""grey"",")
        sb.AppendLine("      ""colors"": {")
        sb.AppendLine("        // --- Window & title bar ---")
        sb.AppendLine("        ""TitleBarTint"": """",                      // Top title bar background (Dark: #59000000)")
        sb.AppendLine("        ""MainPanelTint"": """",                     // Main window body background (Dark: #8C000000)")
        sb.AppendLine("        ""FallbackWindowBackground"": """",          // Base solid window colour behind tints (Dark: #FF111111)")
        sb.AppendLine("        ""WindowOutline"": """",                     // Outer window border on Windows 10 (Dark: #FF2A2A2A)")
        sb.AppendLine("        ""CaptionButtonHover"": """",                // Minimise / maximise button hover fill (Dark: #26FFFFFF)")
        sb.AppendLine("        ""CaptionButtonPressed"": """",              // Minimise / maximise button pressed fill (Dark: #14FFFFFF)")
        sb.AppendLine("        ""CaptionCloseHover"": """",                 // Close (X) button hover fill (Dark: #FFC42B1C)")
        sb.AppendLine("        ""CaptionClosePressed"": """",               // Close (X) button pressed fill (Dark: #FF9E2418)")
        sb.AppendLine()
        sb.AppendLine("        // --- Text, headings & icons ---")
        sb.AppendLine("        ""PageTitle"": """",                         // Settings page title headings (Dark: #FFE2E2E2)")
        sb.AppendLine("        ""SettingLabel"": """",                      // Individual setting row titles (Dark: #FFE2E2E2)")
        sb.AppendLine("        ""TextPrimary"": """",                       // Primary body & control text (Dark: #FFE2E2E2)")
        sb.AppendLine("        ""TextSecondary"": """",                     // Secondary labels & subtle captions (Dark: #FFA8A8A8)")
        sb.AppendLine("        ""TextDescription"": """",                   // Explanatory descriptions under settings (Dark: #FF8A8A8A)")
        sb.AppendLine("        ""TextMuted"": """",                         // Muted/placeholder/disabled text (Dark: #FF6A6A6A)")
        sb.AppendLine("        ""IconForeground"": """",                    // Toolbar, rail & title-bar icons (Dark: #FFC8C8C8)")
        sb.AppendLine("        ""LogText"": """",                           // Server Log console output text (Dark: #FFA8A8A8)")
        sb.AppendLine()
        sb.AppendLine("        // --- Buttons & input controls ---")
        sb.AppendLine("        ""ControlBackground"": """",                 // Standard buttons, text boxes & dropdowns (Dark: #E6161616)")
        sb.AppendLine("        ""ControlHoverBackground"": """",            // Hovered buttons & controls (Dark: #F0222222)")
        sb.AppendLine("        ""ControlPressedBackground"": """",          // Pressed buttons & controls (Dark: #F0101010)")
        sb.AppendLine("        ""ControlBorder"": """",                     // Standard control outline (Dark: #FF2A2A2A)")
        sb.AppendLine("        ""ControlHoverBorder"": """",                // Hovered control outline (Dark: #FF3A3A3A)")
        sb.AppendLine("        ""FocusRing"": """",                         // Keyboard focus outline (Dark: #FF8C8C8C)")
        sb.AppendLine("        ""TextInputFocusBorder"": """",              // Focused text / number input border (Dark: #FF6A6A6A)")
        sb.AppendLine("        ""TextSelection"": """",                     // Highlighted text selection background (Dark: #FF5A5A5A)")
        sb.AppendLine()
        sb.AppendLine("        // --- Run / Stop button ---")
        sb.AppendLine("        ""RunButtonBackground"": """",               // Run / Stop button resting fill (Dark: #F0242424)")
        sb.AppendLine("        ""RunButtonHoverBackground"": """",          // Run / Stop button hover fill (Dark: #F02E2E2E)")
        sb.AppendLine("        ""RunButtonPressedBackground"": """",        // Run / Stop button pressed fill (Dark: #F01A1A1A)")
        sb.AppendLine("        ""RunButtonBorder"": """",                   // Run / Stop button resting border (Dark: #FF363636)")
        sb.AppendLine("        ""RunButtonHoverBorder"": """",              // Run / Stop button hover border (Dark: #FF363636)")
        sb.AppendLine("        ""RunButtonForeground"": """",               // Run / Stop button label text (Dark: #FFE2E2E2)")
        sb.AppendLine("        ""RunButtonIcon"": """",                     // Run / Stop play & stop icon (Dark: #FFE2E2E2)")
        sb.AppendLine()
        sb.AppendLine("        // --- Active toolbar toggles (Web Access / Broadcast when switched on) ---")
        sb.AppendLine("        ""ToggleActiveBackground"": """",            // Active toolbar toggle fill (Dark: #F0383838)")
        sb.AppendLine("        ""ToggleActiveHoverBackground"": """",       // Active toolbar toggle hover fill (Dark: #F0434343)")
        sb.AppendLine("        ""ToggleActiveBorder"": """",                // Active toolbar toggle border (Dark: #FF8A8A8A)")
        sb.AppendLine("        ""ToggleActiveForeground"": """",            // Active toolbar toggle text & icon (Dark: #FFFFFFFF)")
        sb.AppendLine()
        sb.AppendLine("        // --- Advanced Settings bar & toolbar divider ---")
        sb.AppendLine("        ""AdvancedSettingsBackground"": """",        // Advanced Settings bar resting fill (Dark: #D9141414)")
        sb.AppendLine("        ""AdvancedSettingsHoverBackground"": """",   // Advanced Settings bar hover fill (Dark: #E61C1C1C)")
        sb.AppendLine("        ""AdvancedSettingsPressedBackground"": """", // Advanced Settings bar pressed fill (Dark: #E60F0F0F)")
        sb.AppendLine("        ""ToolbarSeparator"": """",                  // Thin vertical divider on the toolbar (Dark: #FF2E2E2E)")
        sb.AppendLine()
        sb.AppendLine("        // --- Dropdown menus ---")
        sb.AppendLine("        ""DropDownBackground"": """",                // Open dropdown popup background (Dark: #FF151515)")
        sb.AppendLine("        ""DropDownItemHover"": """",                 // Hovered dropdown item background (Dark: #FF222222)")
        sb.AppendLine("        ""DropDownItemSelected"": """",              // Selected dropdown item background (Dark: #FF2C2C2C)")
        sb.AppendLine()
        sb.AppendLine("        // --- Navigation rail (left sidebar in Advanced Settings) ---")
        sb.AppendLine("        ""NavRailBackground"": """",                 // Navigation rail background (Dark: #F2141414)")
        sb.AppendLine("        ""NavRailBorder"": """",                     // Navigation rail divider border (Dark: #FF2A2A2A)")
        sb.AppendLine("        ""NavItemHover"": """",                      // Hovered rail item background (Dark: #1AFFFFFF)")
        sb.AppendLine("        ""NavItemSelected"": """",                   // Active rail item background (Dark: #26FFFFFF)")
        sb.AppendLine("        ""NavItemIndicator"": """",                  // Active rail item vertical accent pill (Dark: #FFCFCFCF)")
        sb.AppendLine("        ""NavRailDismissLayer"": """",               // Dimmed overlay behind expanded rail (Dark: #33000000)")
        sb.AppendLine()
        sb.AppendLine("        // --- Settings group cards ---")
        sb.AppendLine("        ""SettingsGroupBackground"": """",           // Settings group card background (Dark: #B3121212)")
        sb.AppendLine("        ""SettingsGroupBorder"": """",               // Settings group card border (Dark: #FF262626)")
        sb.AppendLine()
        sb.AppendLine("        // --- Toggle switches & segmented buttons ---")
        sb.AppendLine("        ""ToggleOffTrack"": """",                    // Toggle switch track when Off (Dark: #FF1C1C1C)")
        sb.AppendLine("        ""ToggleOffKnob"": """",                     // Toggle switch knob when Off (Dark: #FF9A9A9A)")
        sb.AppendLine("        ""ToggleOnTrack"": """",                     // Toggle switch track when On (Dark: #FFD6D6D6)")
        sb.AppendLine("        ""ToggleOnKnob"": """",                      // Toggle switch knob when On (Dark: #FF111111)")
        sb.AppendLine("        ""SegmentSelected"": """",                   // Selected option in segmented controls (Dark: #FF2E2E2E)")
        sb.AppendLine()
        sb.AppendLine("        // --- Scrollbars, progress bar & dialogs ---")
        sb.AppendLine("        ""ScrollThumb"": """",                       // Scrollbar thumb resting colour (Dark: #FF3A3A3A)")
        sb.AppendLine("        ""ScrollThumbHover"": """",                  // Scrollbar thumb hover colour (Dark: #FF555555)")
        sb.AppendLine("        ""ProgressTrack"": """",                     // Progress bar track background (Dark: #FF1C1C1C)")
        sb.AppendLine("        ""ProgressFill"": """",                      // Progress bar active fill (Dark: #FFBDBDBD)")
        sb.AppendLine("        ""DialogBackground"": """"                   // Pop-up message & setup dialog background (Dark: #FF161616)")
        sb.AppendLine("      }")
        sb.AppendLine("    }")
        sb.AppendLine()
        sb.AppendLine("    // -----------------------------------------------------------------------")
        sb.AppendLine("    //  Example: adding another custom theme (uncomment to add ""YellowTheme"")")
        sb.AppendLine("    //  Remember to put a comma after the closing } of ""Custom"" above.")
        sb.AppendLine("    // -----------------------------------------------------------------------")
        sb.AppendLine("    /*")
        sb.AppendLine("    ,{")
        sb.AppendLine("      ""name"": ""YellowTheme"",")
        sb.AppendLine("      ""basedOn"": ""Amber"",")
        sb.AppendLine("      ""mode"": ""dark"",")
        sb.AppendLine("      ""logo"": ""grey"",")
        sb.AppendLine("      ""colors"": {")
        sb.AppendLine("        ""PageTitle"": ""#E0B800"",")
        sb.AppendLine("        ""SettingLabel"": ""#FFD54F"",")
        sb.AppendLine("        ""LogText"": ""#FFD54F"",")
        sb.AppendLine("        ""FocusRing"": ""#FFD54F"",")
        sb.AppendLine("        ""NavItemIndicator"": ""#FFD54F"",")
        sb.AppendLine("        ""ToggleOnTrack"": ""#FFD54F"",")
        sb.AppendLine("        ""ProgressFill"": ""#FFD54F"",")
        sb.AppendLine("        ""RunButtonIcon"": ""#FFD54F"",")
        sb.AppendLine("        ""RunButtonHoverBorder"": ""#E0B800"",")
        sb.AppendLine("        ""ToggleActiveForeground"": ""#FFD54F"",")
        sb.AppendLine("        ""ToggleActiveBorder"": ""#FFD54F""")
        sb.AppendLine("      }")
        sb.AppendLine("    }")
        sb.AppendLine("    */")
        sb.AppendLine("  ]")
        sb.AppendLine("}")
        Return sb.ToString()
    End Function

#End Region

#Region "Helpers"

    ''' <summary>Reads existence, modification timestamp and size of app_themes.json without throwing.</summary>
    Private Shared Sub ReadCustomFileStamp(ByRef exists As Boolean, ByRef writeUtc As DateTime, ByRef length As Long)
        Try
            Dim info As New FileInfo(AppPaths.CustomThemesFile)
            exists = info.Exists
            If exists Then
                writeUtc = info.LastWriteTimeUtc
                length = info.Length
            Else
                writeUtc = DateTime.MinValue
                length = -1
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is System.Security.SecurityException
            exists = False
            writeUtc = DateTime.MinValue
            length = -1
        End Try
    End Sub

    ''' <summary>Reads the Dark theme's colours from DarkTheme.xaml once (before any theme is applied).</summary>
    Private Shared Sub CaptureDarkThemeColors()
        If darkThemeColors IsNot Nothing Then Return
        darkThemeColors = New Dictionary(Of String, Color)(StringComparer.OrdinalIgnoreCase)
        If Application.Current Is Nothing Then Return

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

    ''' <summary>Dark, Light, Prelude, Cyber Magenta, Electric Cyan, Amber, Custom first (in that order), any extra custom themes alphabetically after.</summary>
    Private Shared Function GetSortPosition(themeName As String) As Integer
        Dim position = Array.FindIndex(PreferredThemeOrder, Function(preferred) String.Equals(preferred, themeName, StringComparison.OrdinalIgnoreCase))
        Return If(position < 0, PreferredThemeOrder.Length, position)
    End Function

#End Region

End Class
