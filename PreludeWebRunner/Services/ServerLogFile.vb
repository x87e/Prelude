' =====================================================================
'  ServerLogFile.vb
'  ---------------------------------------------------------------------
'  "Save the server log to a file": copies every Server Log line into
'  logs\llama-server.log next to Prelude, with the date and time.
'
'  Size limit: once the file passes MaxFileBytes it is renamed to
'  llama-server.old.log (replacing any older one) and a fresh file is
'  started, so the logs never use more than about twice that size.
'
'  Used only from the UI thread (MainWindow.AppendServerLog).
' =====================================================================

Imports System.IO
Imports System.Text

Public NotInheritable Class ServerLogFile
    Implements IDisposable

    ''' <summary>Largest size before the file is rotated (5 MB).</summary>
    Private Const MaxFileBytes As Long = 5L * 1024L * 1024L

    ''' <summary>The size is only checked every this many lines (checking every line would be wasteful).</summary>
    Private Const LinesBetweenSizeChecks As Integer = 200

    ''' <summary>Folder and file names (next to PreludeWebRunner.exe).</summary>
    Private Const LogFolderName As String = "logs"
    Private Const LogFileName As String = "llama-server.log"
    Private Const OldLogFileName As String = "llama-server.old.log"

    ''' <summary>Time stamp written at the start of every line.</summary>
    Private Const TimeStampFormat As String = "yyyy-MM-dd HH:mm:ss"

    Private writer As StreamWriter
    Private linesSinceSizeCheck As Integer

    ''' <summary>Full path of the current log file.</summary>
    Public Shared ReadOnly Property CurrentLogPath As String
        Get
            Return Path.Combine(AppPaths.ApplicationFolder, LogFolderName, LogFileName)
        End Get
    End Property

    ''' <summary>Adds one line (opening the file the first time). Failures are ignored - logging must never stop the app.</summary>
    Public Sub WriteLine(line As String)
        Try
            If writer Is Nothing Then OpenWriter()
            writer.WriteLine(DateTime.Now.ToString(TimeStampFormat, Globalization.CultureInfo.InvariantCulture) & "  " & line)

            linesSinceSizeCheck += 1
            If linesSinceSizeCheck >= LinesBetweenSizeChecks Then
                linesSinceSizeCheck = 0
                RotateIfTooLarge()
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Debug.WriteLine("Server log file write failed: " & ex.Message)
            CloseWriter()
        End Try
    End Sub

    ''' <summary>Opens (or creates) the log file for appending.</summary>
    Private Sub OpenWriter()
        Directory.CreateDirectory(Path.GetDirectoryName(CurrentLogPath))
        ' FileShare.ReadWrite: the file can be opened in Notepad while Prelude is still writing to it.
        Dim stream As New FileStream(CurrentLogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)
        writer = New StreamWriter(stream, New UTF8Encoding(False)) With {.AutoFlush = True}
    End Sub

    ''' <summary>Renames a too-large log to llama-server.old.log and starts a new one.</summary>
    Private Sub RotateIfTooLarge()
        If writer.BaseStream.Length < MaxFileBytes Then Return
        CloseWriter()
        Dim oldLogPath = Path.Combine(Path.GetDirectoryName(CurrentLogPath), OldLogFileName)
        If File.Exists(oldLogPath) Then File.Delete(oldLogPath)
        File.Move(CurrentLogPath, oldLogPath)
        OpenWriter()
    End Sub

    Private Sub CloseWriter()
        If writer Is Nothing Then Return
        Try
            writer.Dispose()
        Catch ex As IOException
            ' Closing a broken file - nothing more to do.
        End Try
        writer = Nothing
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        CloseWriter()
    End Sub

End Class
