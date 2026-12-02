' =====================================================================
'  BuiltInFiles.vb
'  ---------------------------------------------------------------------
'  The themes and model presets that are compiled INTO PreludeWebRunner.exe.
'
'  They are ordinary .json files in the project (Themes\*.json and
'  model-defaults.json), marked as <Resource> in PreludeWebRunner.vbproj -
'  the same way the logo pictures are stored. Prelude reads them straight
'  out of the .exe while it runs and never writes them to disk, so a lone
'  copied PreludeWebRunner.exe still has every built-in theme and preset.
'
'  The model presets can still be added to or overridden with a
'  model-defaults.json next to the .exe (see ModelDefaults). Themes are
'  built-in only.
'
'  Adding a built-in theme: add a <Resource> line for it in the .vbproj
'  AND its path to BuiltInThemeFiles below.
' =====================================================================

Imports System.IO
Imports System.Text

Public NotInheritable Class BuiltInFiles

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

#Region "Which files are built in"

    ''' <summary>
    ''' Start of the address of anything compiled into Prelude as a WPF resource ("pack URI").
    ''' The logos use the same form, e.g. pack://application:,,,/Assets/app_logo.png.
    ''' </summary>
    Private Const ResourceAddressPrefix As String = "pack://application:,,,/"

    ''' <summary>The built-in model-family presets (Chat / Coding values per family).</summary>
    Public Const ModelDefaultsFile As String = "model-defaults.json"

    ''' <summary>Every built-in theme, as its path inside Prelude (matching the .vbproj's Resource lines).</summary>
    Public Shared ReadOnly Property BuiltInThemeFiles As String() = {
        "themes/dark.json",
        "themes/light.json",
        "themes/prelude.json",
        "themes/cyber_magenta.json",
        "themes/electric_cyan.json",
        "themes/amber.json"
    }

#End Region

    ''' <summary>
    ''' The full text of a built-in file. Throws IOException if it isn't in the .exe - which would mean
    ''' its <Resource> line is missing from the .vbproj (a build mistake, never a user problem).
    ''' </summary>
    Public Shared Function ReadText(builtInPath As String) As String
        Dim resourceAddress As New Uri(ResourceAddressPrefix & builtInPath, UriKind.Absolute)
        Dim resourceInfo = Application.GetResourceStream(resourceAddress)
        If resourceInfo Is Nothing Then Throw New IOException("The built-in file '" & builtInPath & "' is missing from Prelude.")

        ' StreamReader understands UTF-8 with or without a byte-order mark, as the .json files may have either.
        Using reader As New StreamReader(resourceInfo.Stream, Encoding.UTF8, detectEncodingFromByteOrderMarks:=True)
            Return reader.ReadToEnd()
        End Using
    End Function

End Class
