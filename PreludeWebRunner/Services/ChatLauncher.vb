' =====================================================================
'  ChatLauncher.vb
'  ---------------------------------------------------------------------
'  Opens llama-server's chat page, either:
'    * in the default browser (a normal tab), or
'    * "in its own window": Microsoft Edge or Google Chrome started with
'      --app=<address>, which shows the page in a plain window with no
'      tabs or address bar, so it feels like a separate chat app.
'
'  Edge isn't installed on every PC (e.g. Windows 10 LTSC), so Chrome is
'  tried next, and the default browser is used if neither is found.
'  Browsers are found through Windows' "App Paths" registry entries
'  (where installers register them), then their usual install folders.
' =====================================================================

Imports System.IO
Imports Microsoft.Win32

Public NotInheritable Class ChatLauncher

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>Registry key under which installed programs register their full path.</summary>
    Private Const AppPathsKey As String = "Software\Microsoft\Windows\CurrentVersion\App Paths\"

    ''' <summary>Browsers that support app mode, in the order they are tried.</summary>
    Private Shared ReadOnly AppModeBrowserExeNames As String() = {"msedge.exe", "chrome.exe"}

    ''' <summary>Usual install locations, checked if the registry has no entry (relative to Program Files).</summary>
    Private Shared ReadOnly KnownBrowserSubPaths As String() = {
        "Microsoft\Edge\Application\msedge.exe",
        "Google\Chrome\Application\chrome.exe"
    }

    ''' <summary>Browser switch that opens a page as a standalone app window.</summary>
    Private Const AppModeSwitch As String = "--app="

    ''' <summary>
    ''' Opens the address. Returns "" on success, otherwise a readable reason.
    ''' When asAppWindow is True and no suitable browser is found, falls back to the default browser.
    ''' </summary>
    Public Shared Function Open(address As String, asAppWindow As Boolean) As String
        Try
            If asAppWindow Then
                Dim browserPath = FindAppModeBrowser()
                If browserPath IsNot Nothing Then
                    Using startedProcess = Process.Start(New ProcessStartInfo(browserPath, ServerArgumentsBuilder.QuoteArgument(AppModeSwitch & address)) With {
                        .UseShellExecute = False
                    })
                    End Using
                    Return String.Empty
                End If
            End If

            ' Default browser.
            Using startedProcess = Process.Start(New ProcessStartInfo(address) With {.UseShellExecute = True})
            End Using
            Return String.Empty
        Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse TypeOf ex Is InvalidOperationException
            Return ex.Message
        End Try
    End Function

    ''' <summary>Full path of Edge or Chrome, or Nothing if neither is installed.</summary>
    Public Shared Function FindAppModeBrowser() As String
        ' 1. Registry "App Paths" entries (per-user first, then for all users).
        For Each exeName In AppModeBrowserExeNames
            For Each hive In {Registry.CurrentUser, Registry.LocalMachine}
                Dim registeredPath = ReadAppPath(hive, exeName)
                If registeredPath IsNot Nothing AndAlso File.Exists(registeredPath) Then Return registeredPath
            Next
        Next

        ' 2. Usual install folders.
        Dim programFolders = {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        }
        For Each subPath In KnownBrowserSubPaths
            For Each programFolder In programFolders
                If String.IsNullOrEmpty(programFolder) Then Continue For
                Dim candidate = Path.Combine(programFolder, subPath)
                If File.Exists(candidate) Then Return candidate
            Next
        Next

        Return Nothing
    End Function

    ''' <summary>The default value of App Paths\exeName in the given hive, without quotes (or Nothing).</summary>
    Private Shared Function ReadAppPath(hive As RegistryKey, exeName As String) As String
        Try
            Using appKey = hive.OpenSubKey(AppPathsKey & exeName, writable:=False)
                Dim value = TryCast(appKey?.GetValue(String.Empty), String)
                Return If(value Is Nothing, Nothing, value.Trim().Trim(""""c))
            End Using
        Catch ex As Security.SecurityException
            Return Nothing
        End Try
    End Function

End Class
