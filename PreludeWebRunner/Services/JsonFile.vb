' =====================================================================
'  JsonFile.vb
'  ---------------------------------------------------------------------
'  Small helpers around .NET's built-in DataContractJsonSerializer, so
'  no extra JSON library (NuGet package) is needed.
'
'  Classes that are saved/loaded mark themselves <DataContract> and each
'  saved property <DataMember(Name:="jsonName")>.
' =====================================================================

Imports System.IO
Imports System.Runtime.Serialization.Json
Imports System.Text

Public NotInheritable Class JsonFile

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>Indentation used when writing files, so they stay readable / hand-editable.</summary>
    Private Const IndentText As String = "  "

    ''' <summary>Reads a JSON file into an object. Throws if the file is missing or invalid.</summary>
    Public Shared Function Load(Of T)(filePath As String) As T
        Using fileStream = File.OpenRead(filePath)
            Dim serializer As New DataContractJsonSerializer(GetType(T))
            Return DirectCast(serializer.ReadObject(fileStream), T)
        End Using
    End Function

    ''' <summary>Turns JSON text (e.g. a web response) into an object. Throws if invalid.</summary>
    Public Shared Function Parse(Of T)(jsonText As String) As T
        Using memory As New MemoryStream(Encoding.UTF8.GetBytes(jsonText))
            Dim serializer As New DataContractJsonSerializer(GetType(T))
            Return DirectCast(serializer.ReadObject(memory), T)
        End Using
    End Function

    ''' <summary>
    ''' Writes an object to a JSON file (indented). Writes to a unique temporary file first and then
    ''' swaps it into place in one step, so a crash or lock mid-save can never delete or corrupt the
    ''' existing file (and another process reading at the same moment never sees a missing file).
    ''' </summary>
    Public Shared Sub Save(Of T)(filePath As String, data As T)
        Dim fullPath = Path.GetFullPath(filePath)
        Dim parentFolder = Path.GetDirectoryName(fullPath)
        If Not String.IsNullOrEmpty(parentFolder) AndAlso Not Directory.Exists(parentFolder) Then
            Directory.CreateDirectory(parentFolder)
        End If

        Dim jsonBytes = ToJsonBytes(data)
        Dim temporaryPath = fullPath & "." & Guid.NewGuid().ToString("N") & ".tmp"

        Try
            File.WriteAllBytes(temporaryPath, jsonBytes)
            If Not NativeMethods.MoveFileEx(temporaryPath, fullPath,
                                            NativeMethods.MOVEFILE_REPLACE_EXISTING Or NativeMethods.MOVEFILE_WRITE_THROUGH) Then
                Dim win32Error As New ComponentModel.Win32Exception(Runtime.InteropServices.Marshal.GetLastWin32Error())
                Throw New IOException("Could not save '" & fullPath & "': " & win32Error.Message, win32Error)
            End If
        Finally
            Try
                If File.Exists(temporaryPath) Then File.Delete(temporaryPath)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                ' A leftover .tmp file is harmless if clean-up isn't allowed.
            End Try
        End Try
    End Sub

    ''' <summary>Turns an object into indented JSON text (the same format Save writes).</summary>
    Public Shared Function ToJsonText(Of T)(data As T) As String
        Return Encoding.UTF8.GetString(ToJsonBytes(data))
    End Function

    ''' <summary>Serialises an object to indented UTF-8 JSON bytes (no byte-order mark).</summary>
    Private Shared Function ToJsonBytes(Of T)(data As T) As Byte()
        Dim serializer As New DataContractJsonSerializer(GetType(T))
        Using memory As New MemoryStream()
            Using writer = JsonReaderWriterFactory.CreateJsonWriter(memory, Encoding.UTF8, False, True, IndentText)
                serializer.WriteObject(writer, data)
                writer.Flush()
            End Using
            Return memory.ToArray()
        End Using
    End Function

    ''' <summary>
    ''' Returns text as a quoted JSON string, escaping quotes, backslashes and control characters
    ''' (used when building small JSON snippets by hand).
    ''' </summary>
    Public Shared Function ToJsonString(text As String) As String
        Dim builder As New StringBuilder("""")
        For Each character In If(text, String.Empty)
            Select Case character
                Case """"c : builder.Append("\""")
                Case "\"c : builder.Append("\\")
                Case ControlChars.Cr : builder.Append("\r")
                Case ControlChars.Lf : builder.Append("\n")
                Case ControlChars.Tab : builder.Append("\t")
                Case Else
                    ' Any other control character is written as a \uXXXX code.
                    If Char.IsControl(character) Then
                        builder.Append("\u").Append(AscW(character).ToString("x4"))
                    Else
                        builder.Append(character)
                    End If
            End Select
        Next
        builder.Append(""""c)
        Return builder.ToString()
    End Function

End Class
