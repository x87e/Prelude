' =====================================================================
'  McpWebServer.vb
'  ---------------------------------------------------------------------
'  Prelude's built-in web tool server.
'
'  When Web Access is on, llama-server is started with
'  "--mcp-servers-config mcp-servers.json", which tells it to launch
'      PreludeWebRunner.exe --mcp-web-server
'  as a helper process. llama-server and the helper talk MCP (Model
'  Context Protocol): one JSON-RPC message per line on standard input /
'  output. No window is shown in this mode.
'
'  Tools offered (llama-server adds the server name "web" in front):
'      web_search      - search the web          (argument: query)
'      web_fetch_page  - read one page as text   (argument: url)
'
'  Messages handled:
'      initialize                -> server name, version, "we have tools"
'      notifications/initialized -> (no reply; notifications never get one)
'      ping                      -> empty reply
'      tools/list                -> the two tool definitions
'      tools/call                -> run the tool, reply with its text
'  Anything else with an id gets a "method not found" error.
'
'  Settings (provider, key, limits) are read from app_config.json next
'  to the .exe, so nothing secret appears on any command line.
' =====================================================================

Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Web.Script.Serialization

Public NotInheritable Class McpWebServer

    ' Shared-only; never instantiated.
    Private Sub New()
    End Sub

#Region "Constants"

    ''' <summary>Command-line switch that starts the app in tool-server mode instead of showing the window.</summary>
    Public Const CommandLineSwitch As String = "--mcp-web-server"

    ''' <summary>Name of this server in mcp-servers.json; llama-server prefixes tool names with it.</summary>
    Public Const ServerName As String = "web"

    ''' <summary>Tool names as this server declares them (llama-server shows them as web_search / web_fetch_page).</summary>
    Public Const SearchToolName As String = "search"
    Public Const FetchPageToolName As String = "fetch_page"

    ''' <summary>MCP version used if llama-server doesn't say which it wants.</summary>
    Private Const DefaultProtocolVersion As String = "2025-06-18"
    Private Const ServerVersion As String = "1.0.0"
    Private Const JsonRpcVersion As String = "2.0"

    ' Standard JSON-RPC error codes.
    Private Const InvalidRequestCode As Integer = -32600
    Private Const MethodNotFoundCode As Integer = -32601
    Private Const ParseErrorCode As Integer = -32700

    ''' <summary>Cached settings + last modified time of app_config.json, so option changes apply on the next tool call.</summary>
    Private Shared cachedWebService As WebSearchService
    Private Shared cachedSettingsTimestampUtc As DateTime = DateTime.MinValue

#End Region

    ''' <summary>
    ''' Runs the message loop until llama-server closes our input. Returns the process exit code.
    ''' </summary>
    Public Shared Function Run() As Integer
        Dim serializer As New JavaScriptSerializer() With {.MaxJsonLength = Integer.MaxValue}

        ' UTF-8 without a byte-order mark, "\n" line endings, flushed after every message.
        Using input As New StreamReader(Console.OpenStandardInput(), New UTF8Encoding(False))
            Using output As New StreamWriter(Console.OpenStandardOutput(), New UTF8Encoding(False))
                output.NewLine = vbLf
                output.AutoFlush = True

                Do
                    Dim line = input.ReadLine()
                    If line Is Nothing Then Exit Do            ' llama-server closed the pipe: time to exit.
                    If line.Trim().Length = 0 Then Continue Do

                    Dim reply = HandleMessage(line, serializer)
                    If reply IsNot Nothing Then output.WriteLine(serializer.Serialize(reply))
                Loop
            End Using
        End Using

        Return 0
    End Function

    ''' <summary>Returns a WebSearchService using the latest app_config.json (reloaded only when the file changes).</summary>
    Private Shared Function GetWebService() As WebSearchService
        Dim currentWriteUtc = DateTime.MinValue
        Try
            If File.Exists(AppPaths.AppSettingsFile) Then
                currentWriteUtc = File.GetLastWriteTimeUtc(AppPaths.AppSettingsFile)
            End If
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try

        If cachedWebService Is Nothing OrElse currentWriteUtc <> cachedSettingsTimestampUtc Then
            cachedWebService = New WebSearchService(AppSettings.LoadOrDefault())
            cachedSettingsTimestampUtc = currentWriteUtc
        End If
        Return cachedWebService
    End Function

#Region "Message handling"

    ''' <summary>Handles one incoming message; returns the reply object, or Nothing for notifications.</summary>
    Private Shared Function HandleMessage(line As String, serializer As JavaScriptSerializer) As Object
        Dim message As Dictionary(Of String, Object)
        Try
            message = TryCast(serializer.DeserializeObject(line), Dictionary(Of String, Object))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            Return ErrorReply(Nothing, ParseErrorCode, "Invalid JSON: " & ex.Message)
        End Try
        If message Is Nothing Then Return ErrorReply(Nothing, ParseErrorCode, "Expected a JSON object.")

        Dim id = GetValue(message, "id")
        ' Messages without an id are notifications (or replies to us): JSON-RPC 2.0 never answers them.
        Dim isNotification = Not message.ContainsKey("id")
        If isNotification Then Return Nothing

        Dim methodValue = GetValue(message, "method")
        Dim method = TryCast(methodValue, String)
        If String.IsNullOrEmpty(method) Then
            Return ErrorReply(id, InvalidRequestCode, "Missing or invalid 'method' string.")
        End If

        Dim parameters = TryCast(GetValue(message, "params"), Dictionary(Of String, Object))

        Select Case method
            Case "initialize"
                Return ResultReply(id, BuildInitializeResult(parameters))
            Case "ping"
                Return ResultReply(id, New Dictionary(Of String, Object)())
            Case "tools/list"
                Return ResultReply(id, New Dictionary(Of String, Object) From {{"tools", BuildToolDefinitions()}})
            Case "tools/call"
                Return ResultReply(id, RunTool(parameters, GetWebService()))
            Case Else
                Return ErrorReply(id, MethodNotFoundCode, "Unknown method: " & method)
        End Select
    End Function

    ''' <summary>Reply to "initialize": agree the protocol version and say we provide tools.</summary>
    Private Shared Function BuildInitializeResult(parameters As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim requestedVersion = TryCast(GetValue(parameters, "protocolVersion"), String)
        Return New Dictionary(Of String, Object) From {
            {"protocolVersion", If(String.IsNullOrEmpty(requestedVersion), DefaultProtocolVersion, requestedVersion)},
            {"capabilities", New Dictionary(Of String, Object) From {{"tools", New Dictionary(Of String, Object)()}}},
            {"serverInfo", New Dictionary(Of String, Object) From {{"name", "prelude-web"}, {"version", ServerVersion}}}
        }
    End Function

    ''' <summary>
    ''' The tool definitions the model sees. The descriptions matter: they are how the model decides
    ''' when to search, so they say plainly when to use each tool and include today's date.
    ''' </summary>
    Private Shared Function BuildToolDefinitions() As Object()
        Dim today = DateTime.Now.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture)

        Dim searchTool As New Dictionary(Of String, Object) From {
            {"name", SearchToolName},
            {"description", "Search the web for current or factual information you don't know or that may have changed " &
                            "(news, prices, versions, people, events, documentation). Today is " & today & ". " &
                            "Returns titles, links and short snippets; fetch a page to read it in full."},
            {"inputSchema", New Dictionary(Of String, Object) From {
                {"type", "object"},
                {"properties", New Dictionary(Of String, Object) From {
                    {"query", New Dictionary(Of String, Object) From {
                        {"type", "string"},
                        {"description", "What to search for, as you would type it into a search engine."}}}}},
                {"required", New Object() {"query"}}}}
        }

        Dim fetchTool As New Dictionary(Of String, Object) From {
            {"name", FetchPageToolName},
            {"description", "Read the text of one web page, e.g. a search result. Use after searching to get details, " &
                            "or when the user gives you a link."},
            {"inputSchema", New Dictionary(Of String, Object) From {
                {"type", "object"},
                {"properties", New Dictionary(Of String, Object) From {
                    {"url", New Dictionary(Of String, Object) From {
                        {"type", "string"},
                        {"description", "The full address of the page, starting with http:// or https://."}}}}},
                {"required", New Object() {"url"}}}}
        }

        Return New Object() {searchTool, fetchTool}
    End Function

    ''' <summary>
    ''' Runs a tool. Problems (no results, blocked page, network error) are returned as tool output with
    ''' isError = true, so the model can read what went wrong and try something else.
    ''' </summary>
    Private Shared Function RunTool(parameters As Dictionary(Of String, Object), webService As WebSearchService) As Dictionary(Of String, Object)
        Dim toolName = ReadStringArgument(parameters, "name")
        Dim arguments = TryCast(GetValue(parameters, "arguments"), Dictionary(Of String, Object))

        Try
            Select Case toolName
                Case SearchToolName
                    Dim query = ReadStringArgument(arguments, "query")
                    ' Task.Run keeps the async web code off this thread, so waiting for it here can't deadlock.
                    Dim results = Task.Run(Function() webService.SearchAsync(query, CancellationToken.None)).GetAwaiter().GetResult()
                    Return ToolResult(WebSearchService.FormatResults(query, results), isError:=False)

                Case FetchPageToolName
                    Dim address = ReadStringArgument(arguments, "url")
                    Dim pageText = Task.Run(Function() webService.FetchPageTextAsync(address, CancellationToken.None)).GetAwaiter().GetResult()
                    Return ToolResult(pageText, isError:=False)

                Case Else
                    Return ToolResult("Unknown tool: " & toolName, isError:=True)
            End Select
        Catch ex As Exception
            Return ToolResult("Web access failed: " & ex.Message, isError:=True)
        End Try
    End Function

    ''' <summary>Reads a string argument safely (converts simple numbers/booleans, returns "" for missing or complex objects).</summary>
    Private Shared Function ReadStringArgument(container As Dictionary(Of String, Object), key As String) As String
        Dim raw = GetValue(container, key)
        If raw Is Nothing Then Return String.Empty
        Dim asString = TryCast(raw, String)
        If asString IsNot Nothing Then Return asString
        If TypeOf raw Is ValueType Then Return Convert.ToString(raw, CultureInfo.InvariantCulture)
        Return String.Empty
    End Function

#End Region

#Region "Reply builders"

    Private Shared Function ToolResult(text As String, isError As Boolean) As Dictionary(Of String, Object)
        Return New Dictionary(Of String, Object) From {
            {"content", New Object() {New Dictionary(Of String, Object) From {{"type", "text"}, {"text", text}}}},
            {"isError", isError}
        }
    End Function

    Private Shared Function ResultReply(id As Object, result As Object) As Dictionary(Of String, Object)
        Return New Dictionary(Of String, Object) From {{"jsonrpc", JsonRpcVersion}, {"id", id}, {"result", result}}
    End Function

    Private Shared Function ErrorReply(id As Object, code As Integer, errorMessage As String) As Dictionary(Of String, Object)
        Return New Dictionary(Of String, Object) From {
            {"jsonrpc", JsonRpcVersion},
            {"id", id},
            {"error", New Dictionary(Of String, Object) From {{"code", code}, {"message", errorMessage}}}
        }
    End Function

    ''' <summary>Safe dictionary read (Nothing if the container or key is missing).</summary>
    Private Shared Function GetValue(container As Dictionary(Of String, Object), key As String) As Object
        If container Is Nothing Then Return Nothing
        Dim value As Object = Nothing
        Return If(container.TryGetValue(key, value), value, Nothing)
    End Function

#End Region

#Region "Config file for llama-server"

    ''' <summary>
    ''' Writes mcp-servers.json (Cursor-style format read by llama-server's --mcp-servers-config),
    ''' pointing at this program in tool-server mode.
    ''' </summary>
    Public Shared Sub WriteServersConfig(configPath As String, toolTimeoutMilliseconds As Integer)
        Dim exePath = Reflection.Assembly.GetExecutingAssembly().Location
        Dim config As New Dictionary(Of String, Object) From {
            {"mcpServers", New Dictionary(Of String, Object) From {
                {ServerName, New Dictionary(Of String, Object) From {
                    {"command", exePath},
                    {"args", New Object() {CommandLineSwitch}},
                    {"cwd", Path.GetDirectoryName(exePath)},
                    {"timeout_ms", toolTimeoutMilliseconds}}}}}
        }
        Dim serializer As New JavaScriptSerializer()
        File.WriteAllText(configPath, serializer.Serialize(config), New UTF8Encoding(False))
    End Sub

#End Region

End Class
