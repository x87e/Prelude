' =====================================================================
'  FirewallRule.vb
'  ---------------------------------------------------------------------
'  Adds / removes one Windows Firewall rule so other devices on the same
'  local network can reach llama-server while Broadcast is on - including
'  on networks set to "Public" (where Windows blocks incoming connections
'  by default).
'
'  The rule is deliberately narrow. It allows only:
'    * the program llama-server.exe in the llama folder in use
'    * incoming TCP on the chosen port
'    * from addresses on the same local subnet ("localsubnet"), so not from
'      the internet
'    * on Private and Public network profiles
'
'  Adding the rule also clears any rules Windows created for the same
'  llama-server.exe from its own prompt (a block rule there would win).
'
'  Changing firewall rules needs administrator rights, so the commands run
'  from a small temporary .cmd file started with "runas" (one Windows
'  admin prompt). Checking whether the rule exists needs no admin rights.
' =====================================================================

Imports System.ComponentModel
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions

''' <summary>Whether Prelude's Windows Firewall rule exists and matches the current llama-server.exe and port.</summary>
Public Enum FirewallRuleStatus
    Missing
    MatchesCurrentSettings
    OutOfDate
End Enum

Public NotInheritable Class FirewallRule

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>Name shown in Windows Defender Firewall > Inbound Rules.</summary>
    Public Const RuleName As String = "Prelude Broadcast (llama-server)"

    ''' <summary>Windows error code when the user answers "No" to the admin prompt.</summary>
    Private Const UserCancelledAdminPrompt As Integer = 1223

    ''' <summary>Longest wait for netsh to finish.</summary>
    Private Const CommandTimeoutMilliseconds As Integer = 30000

    ''' <summary>True if a rule with our name exists (no admin rights needed to check).</summary>
    Public Shared Function Exists() As Boolean
        Return GetStatus(Nothing, 0) <> FirewallRuleStatus.Missing
    End Function

    ''' <summary>
    ''' Checks whether Prelude's firewall rule exists and (when llamaServerPath and port are given)
    ''' whether it still points at the current llama-server.exe and port. Needs no admin rights.
    ''' </summary>
    Public Shared Function GetStatus(llamaServerPath As String, port As Integer) As FirewallRuleStatus
        Try
            Dim startInfo As New ProcessStartInfo("netsh.exe", "advfirewall firewall show rule name=""" & RuleName & """ verbose") With {
                .UseShellExecute = False,
                .CreateNoWindow = True,
                .RedirectStandardOutput = True,
                .RedirectStandardError = True
            }
            Using checkProcess = Process.Start(startInfo)
                If checkProcess Is Nothing Then Return FirewallRuleStatus.Missing
                ' Read both streams at the same time so netsh can never block on a full pipe.
                Dim outputTask = checkProcess.StandardOutput.ReadToEndAsync()
                Dim errorTask = checkProcess.StandardError.ReadToEndAsync()

                If Not checkProcess.WaitForExit(CommandTimeoutMilliseconds) Then
                    Try
                        checkProcess.Kill()
                    Catch ex As InvalidOperationException
                    End Try
                    Return FirewallRuleStatus.Missing
                End If
                Task.WaitAll({outputTask, errorTask}, 2000)
                If checkProcess.ExitCode <> 0 Then Return FirewallRuleStatus.Missing

                If String.IsNullOrEmpty(llamaServerPath) OrElse port <= 0 Then
                    Return FirewallRuleStatus.MatchesCurrentSettings
                End If

                Dim outputText = If(outputTask.IsCompleted, outputTask.Result, String.Empty)
                Dim fullExePath = Path.GetFullPath(llamaServerPath)
                Dim hasMatchingExe = outputText.IndexOf(fullExePath, StringComparison.OrdinalIgnoreCase) >= 0
                Dim portText = port.ToString(CultureInfo.InvariantCulture)
                Dim hasMatchingPort = Regex.IsMatch(outputText, "(?<!\d)" & Regex.Escape(portText) & "(?!\d)")

                Return If(hasMatchingExe AndAlso hasMatchingPort,
                          FirewallRuleStatus.MatchesCurrentSettings,
                          FirewallRuleStatus.OutOfDate)
            End Using
        Catch ex As Exception When TypeOf ex Is Win32Exception OrElse TypeOf ex Is InvalidOperationException
            Return FirewallRuleStatus.Missing
        End Try
    End Function

    ''' <summary>
    ''' Creates (or re-creates) the rule for this llama-server.exe and port. Shows one admin prompt.
    ''' Returns an empty string on success, otherwise a readable reason.
    ''' </summary>
    Public Shared Function Add(llamaServerPath As String, port As Integer) As String
        Dim escapedPath = EscapeBatchText(llamaServerPath)
        Dim escapedRuleName = EscapeBatchText(RuleName)

        Dim script As New StringBuilder()
        script.AppendLine("@echo off")
        ' UTF-8 code page so folder paths with accented or non-Latin characters aren't mangled.
        script.AppendLine("chcp 65001 >nul")
        ' Remove any older copy of our rule first (e.g. made for a different port or folder).
        script.AppendLine("netsh advfirewall firewall delete rule name=""" & escapedRuleName & """ >nul 2>&1")
        ' Also remove rules Windows itself created for this llama-server.exe from its "allow access?" prompt.
        ' On a Public network that prompt can leave a BLOCK rule, and block rules beat allow rules.
        script.AppendLine("netsh advfirewall firewall delete rule name=all program=""" & escapedPath & """ >nul 2>&1")
        script.AppendLine("netsh advfirewall firewall add rule name=""" & escapedRuleName & """ dir=in action=allow" &
                          " program=""" & escapedPath & """ protocol=TCP localport=" & port &
                          " remoteip=localsubnet profile=private,public enable=yes")
        script.AppendLine("exit /b %errorlevel%")
        Return RunElevated(script.ToString())
    End Function

    ''' <summary>Deletes the rule. Shows one admin prompt. Returns "" on success, otherwise a reason.</summary>
    Public Shared Function Remove() As String
        Dim escapedRuleName = EscapeBatchText(RuleName)
        Dim script As New StringBuilder()
        script.AppendLine("@echo off")
        script.AppendLine("chcp 65001 >nul")
        script.AppendLine("netsh advfirewall firewall delete rule name=""" & escapedRuleName & """")
        script.AppendLine("exit /b %errorlevel%")
        Return RunElevated(script.ToString())
    End Function

    ''' <summary>Doubles % signs so cmd.exe doesn't expand them as environment variables inside a quoted path.</summary>
    Private Shared Function EscapeBatchText(text As String) As String
        Return If(text, String.Empty).Replace("""", String.Empty).Replace("%", "%%")
    End Function

    ''' <summary>Runs a small UTF-8 batch script with administrator rights and waits for it.</summary>
    Private Shared Function RunElevated(scriptText As String) As String
        Dim scriptPath = Path.Combine(Path.GetTempPath(), "prelude-firewall-" & Guid.NewGuid().ToString("N") & ".cmd")
        Try
            File.WriteAllText(scriptPath, scriptText, New UTF8Encoding(encoderShouldEmitUTF8Identifier:=False))

            Dim startInfo As New ProcessStartInfo(scriptPath) With {
                .UseShellExecute = True,
                .Verb = "runas",
                .WindowStyle = ProcessWindowStyle.Hidden
            }
            Using elevatedProcess = Process.Start(startInfo)
                If elevatedProcess Is Nothing Then Return "Windows Firewall command could not be started."
                If Not elevatedProcess.WaitForExit(CommandTimeoutMilliseconds) Then Return "Windows Firewall didn't respond in time."
                Return If(elevatedProcess.ExitCode = 0, String.Empty, "Windows Firewall reported error " & elevatedProcess.ExitCode & ".")
            End Using
        Catch ex As Win32Exception When ex.NativeErrorCode = UserCancelledAdminPrompt
            Return "Cancelled - administrator permission is needed to change firewall rules."
        Catch ex As Exception When TypeOf ex Is Win32Exception OrElse
                                   TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is InvalidOperationException
            Return "Couldn't run Windows Firewall command: " & ex.Message
        Finally
            Try
                If File.Exists(scriptPath) Then File.Delete(scriptPath)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' A leftover temp file is harmless.
            End Try
        End Try
    End Function

End Class
