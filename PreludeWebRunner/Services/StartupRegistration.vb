' =====================================================================
'  StartupRegistration.vb
'  ---------------------------------------------------------------------
'  "Start with Windows": adds or removes Prelude in the current user's
'  Run list in the registry:
'
'    HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run
'        "Prelude Local Model Runner" = "C:\...\PreludeWebRunner.exe" --startup
'
'  This is the same list Task Manager's "Startup apps" tab shows (and can
'  switch off). It is per-user, so no administrator prompt is needed.
'  The registry itself is the saved setting - nothing is kept in
'  app-settings.json - so the switch always shows the real state.
'
'  "--startup" tells Prelude it was started by Windows, so "Start
'  minimised" applies only then and not when you open it yourself.
' =====================================================================

Imports Microsoft.Win32

Public NotInheritable Class StartupRegistration

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>The per-user list of programs Windows starts at sign-in.</summary>
    Private Const RunKeyPath As String = "Software\Microsoft\Windows\CurrentVersion\Run"

    ''' <summary>Name of Prelude's entry in that list.</summary>
    Private Const RunValueName As String = "Prelude Local Model Runner"

    ''' <summary>Command-line switch added to the entry so Prelude knows Windows started it.</summary>
    Public Const StartedByWindowsSwitch As String = "--startup"

    ''' <summary>True if Prelude is in the Run list (pointing at any copy of Prelude).</summary>
    Public Shared Function IsEnabled() As Boolean
        Using runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable:=False)
            Return runKey IsNot Nothing AndAlso runKey.GetValue(RunValueName) IsNot Nothing
        End Using
    End Function

    ''' <summary>Adds (or updates) the entry so this copy of Prelude starts at sign-in.</summary>
    Public Shared Sub Enable()
        Using runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath)
            runKey.SetValue(RunValueName, BuildCommand(), RegistryValueKind.String)
        End Using
    End Sub

    ''' <summary>Removes the entry (does nothing if it isn't there).</summary>
    Public Shared Sub Disable()
        Using runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable:=True)
            If runKey IsNot Nothing Then runKey.DeleteValue(RunValueName, throwOnMissingValue:=False)
        End Using
    End Sub

    ''' <summary>
    ''' If the entry exists but points at an older location (Prelude was moved or rebuilt elsewhere),
    ''' points it at this copy instead. Called once on start-up.
    ''' </summary>
    Public Shared Sub RefreshPathIfEnabled()
        Using runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable:=True)
            If runKey Is Nothing Then Return
            Dim currentCommand = TryCast(runKey.GetValue(RunValueName), String)
            If currentCommand Is Nothing Then Return
            Dim expectedCommand = BuildCommand()
            If Not String.Equals(currentCommand, expectedCommand, StringComparison.OrdinalIgnoreCase) Then
                runKey.SetValue(RunValueName, expectedCommand, RegistryValueKind.String)
            End If
        End Using
    End Sub

    ''' <summary>"full\path\PreludeWebRunner.exe" --startup</summary>
    Private Shared Function BuildCommand() As String
        Dim exePath = Process.GetCurrentProcess().MainModule.FileName
        Return ServerArgumentsBuilder.QuoteArgument(exePath) & " " & StartedByWindowsSwitch
    End Function

End Class
