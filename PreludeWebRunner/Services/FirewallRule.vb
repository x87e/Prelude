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
Imports System.IO
Imports System.Text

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
        Dim startInfo As New ProcessStartInfo("netsh.exe", "advfirewall firewall show rule name=""" & RuleName & """") With {
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True
        }
        Using checkProcess = Process.Start(startInfo)
            ' Read the output so netsh can't block on a full pipe; the exit code is what matters.
            checkProcess.StandardOutput.ReadToEnd()
            checkProcess.WaitForExit(CommandTimeoutMilliseconds)
            ' netsh exits with 0 when at least one matching rule was found.
            Return checkProcess.HasExited AndAlso checkProcess.ExitCode = 0
        End Using
    End Function

    ''' <summary>
    ''' Creates (or re-creates) the rule for this llama-server.exe and port. Shows one admin prompt.
    ''' Returns an empty string on success, otherwise a readable reason.
    ''' </summary>
    Public Shared Function Add(llamaServerPath As String, port As Integer) As String
        Dim script As New StringBuilder()
        script.AppendLine("@echo off")
        ' Remove any older copy of our rule first (e.g. made for a different port or folder).
        script.AppendLine("netsh advfirewall firewall delete rule name=""" & RuleName & """ >nul 2>&1")
        ' Also remove rules Windows itself created for this llama-server.exe from its "allow access?" prompt.
        ' On a Public network that prompt can leave a BLOCK rule, and block rules beat allow rules.
        script.AppendLine("netsh advfirewall firewall delete rule name=all program=""" & llamaServerPath & """ >nul 2>&1")
        script.AppendLine("netsh advfirewall firewall add rule name=""" & RuleName & """ dir=in action=allow" &
                          " program=""" & llamaServerPath & """ protocol=TCP localport=" & port &
                          " remoteip=localsubnet profile=private,public enable=yes")
        script.AppendLine("exit /b %errorlevel%")
        Return RunElevated(script.ToString())
    End Function

    ''' <summary>Deletes the rule. Shows one admin prompt. Returns "" on success, otherwise a reason.</summary>
    Public Shared Function Remove() As String
        Dim script As New StringBuilder()
        script.AppendLine("@echo off")
        script.AppendLine("netsh advfirewall firewall delete rule name=""" & RuleName & """")
        script.AppendLine("exit /b %errorlevel%")
        Return RunElevated(script.ToString())
    End Function

    ''' <summary>Runs a small batch script with administrator rights and waits for it.</summary>
    Private Shared Function RunElevated(scriptText As String) As String
        Dim scriptPath = Path.Combine(Path.GetTempPath(), "prelude-firewall-" & Guid.NewGuid().ToString("N") & ".cmd")
        File.WriteAllText(scriptPath, scriptText, Encoding.ASCII)
        Try
            Dim startInfo As New ProcessStartInfo(scriptPath) With {
                .UseShellExecute = True,
                .Verb = "runas",
                .WindowStyle = ProcessWindowStyle.Hidden
            }
            Using elevatedProcess = Process.Start(startInfo)
                If Not elevatedProcess.WaitForExit(CommandTimeoutMilliseconds) Then Return "Windows Firewall didn't respond in time."
                Return If(elevatedProcess.ExitCode = 0, String.Empty, "Windows Firewall reported error " & elevatedProcess.ExitCode & ".")
            End Using
        Catch ex As Win32Exception When ex.NativeErrorCode = UserCancelledAdminPrompt
            Return "Cancelled - administrator permission is needed to change firewall rules."
        Finally
            Try
                File.Delete(scriptPath)
            Catch ex As IOException
                ' A leftover temp file is harmless.
            End Try
        End Try
    End Function

End Class
