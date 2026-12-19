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
'  app_config.json - so the switch always shows the real state.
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

    ''' <summary>Where Task Manager's "Startup apps" tab records entries the user has disabled.</summary>
    Private Const StartupApprovedRunKeyPath As String = "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"

    ''' <summary>Name of Prelude's entry in that list.</summary>
    Private Const RunValueName As String = "Prelude Local Model Runner"

    ''' <summary>Command-line switch added to the entry so Prelude knows Windows started it.</summary>
    Public Const StartedByWindowsSwitch As String = "--startup"

    ''' <summary>True if Prelude is in the Run list AND hasn't been disabled in Task Manager's Startup apps tab.</summary>
    Public Shared Function IsEnabled() As Boolean
        Using runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable:=False)
            If runKey Is Nothing OrElse runKey.GetValue(RunValueName) Is Nothing Then Return False
        End Using
        Return Not IsDisabledInTaskManager()
    End Function

    ''' <summary>Adds (or updates) the entry so this copy of Prelude starts at sign-in (also re-enabling it if disabled in Task Manager).</summary>
    Public Shared Sub Enable()
        Using runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath)
            runKey.SetValue(RunValueName, BuildCommand(), RegistryValueKind.String)
        End Using
        Using approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedRunKeyPath, writable:=True)
            If approvedKey IsNot Nothing Then approvedKey.DeleteValue(RunValueName, throwOnMissingValue:=False)
        End Using
    End Sub

    ''' <summary>Removes the entry (does nothing if it isn't there).</summary>
    Public Shared Sub Disable()
        Using runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable:=True)
            If runKey IsNot Nothing Then runKey.DeleteValue(RunValueName, throwOnMissingValue:=False)
        End Using
        Using approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedRunKeyPath, writable:=True)
            If approvedKey IsNot Nothing Then approvedKey.DeleteValue(RunValueName, throwOnMissingValue:=False)
        End Using
    End Sub

    ''' <summary>
    ''' If the entry exists (and isn't disabled in Task Manager) but points at an older location,
    ''' points it at this copy instead. Called once on start-up.
    ''' </summary>
    Public Shared Sub RefreshPathIfEnabled()
        If IsDisabledInTaskManager() Then Return
        Using runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable:=False)
            If runKey Is Nothing Then Return
            Dim currentCommand = TryCast(runKey.GetValue(RunValueName), String)
            If currentCommand Is Nothing Then Return
            Dim expectedCommand = BuildCommand()
            If String.Equals(currentCommand, expectedCommand, StringComparison.OrdinalIgnoreCase) Then Return
        End Using

        Using writableRunKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable:=True)
            If writableRunKey IsNot Nothing Then
                writableRunKey.SetValue(RunValueName, BuildCommand(), RegistryValueKind.String)
            End If
        End Using
    End Sub

    ''' <summary>Task Manager marks a disabled start-up entry with an odd first byte (e.g. 0x03); even (0x02 / 0x06) or absent = enabled.</summary>
    Private Shared Function IsDisabledInTaskManager() As Boolean
        Using approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedRunKeyPath, writable:=False)
            If approvedKey Is Nothing Then Return False
            Dim statusBytes = TryCast(approvedKey.GetValue(RunValueName), Byte())
            Return statusBytes IsNot Nothing AndAlso statusBytes.Length > 0 AndAlso (statusBytes(0) And 1) = 1
        End Using
    End Function

    ''' <summary>"full\path\PreludeWebRunner.exe" --startup</summary>
    Private Shared Function BuildCommand() As String
        Dim exePath = Reflection.Assembly.GetExecutingAssembly().Location
        Return ServerArgumentsBuilder.QuoteArgument(exePath) & " " & StartedByWindowsSwitch
    End Function

End Class
