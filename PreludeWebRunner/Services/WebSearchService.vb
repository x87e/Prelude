' =====================================================================
'  WebSearchService.vb
'  ---------------------------------------------------------------------
'  The two web abilities given to models when Web Access is on:
'
'    SearchAsync          - search the web, return titles / links / snippets
'    FetchPageTextAsync   - download one page and turn it into plain text
'
'  Search providers:
'    DuckDuckGo  - no account or key needed (default). Uses DuckDuckGo's
'                  plain-HTML results page, so very heavy use can trigger
'                  its "are you a robot" check for a few minutes.
'    Brave       - Brave Search API; needs a (free tier) API key.
'    SearXNG     - your own SearXNG instance; JSON output must be enabled.
'
'  Safety: by default pages on this PC or the local network (router admin
'  pages, NAS, etc.) are refused, including when a public page redirects
'  there. Downloads are capped in size and text is capped in length so a
'  huge page can't flood the model's context.
'
'  Used by the built-in tool server (McpWebServer) and the "Test search"
'  button on the Web Access settings page.
' =====================================================================

Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Net.Sockets
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Web.Script.Serialization

''' <summary>One search result.</summary>
Public Class WebSearchResult
    Public Property Title As String
    Public Property Url As String
    Public Property Snippet As String
End Class

''' <summary>A choice in the "Search provider" dropdown.</summary>
Public Class WebSearchProviderOption
    Public Property Id As String
    Public Property DisplayName As String

    Public Overrides Function ToString() As String
        Return DisplayName
    End Function

    Public Shared ReadOnly Property All As List(Of WebSearchProviderOption) = New List(Of WebSearchProviderOption) From {
        New WebSearchProviderOption With {.Id = WebSearchService.DuckDuckGoProviderId, .DisplayName = "DuckDuckGo (no key needed)"},
        New WebSearchProviderOption With {.Id = WebSearchService.BraveProviderId, .DisplayName = "Brave Search API (needs API key)"},
        New WebSearchProviderOption With {.Id = WebSearchService.SearxngProviderId, .DisplayName = "SearXNG (your own instance)"}
    }

    Public Shared Function FindById(providerId As String) As WebSearchProviderOption
        Dim match = All.FirstOrDefault(Function(provider) String.Equals(provider.Id, providerId, StringComparison.OrdinalIgnoreCase))
        Return If(match, All.First())
    End Function
End Class

Public Class WebSearchService

#Region "Constants"

    ' Provider IDs saved in app_config.json.
    Public Const DuckDuckGoProviderId As String = "duckduckgo"
    Public Const BraveProviderId As String = "brave"
    Public Const SearxngProviderId As String = "searxng"

    Private Const DuckDuckGoHtmlUrl As String = "https://html.duckduckgo.com/html/"
    Private Const BraveSearchUrl As String = "https://api.search.brave.com/res/v1/web/search"
    Private Const BraveKeyHeader As String = "X-Subscription-Token"

    ''' <summary>
    ''' Many sites refuse requests that don't look like a browser, so a normal browser identity is sent,
    ''' with the app name added at the end.
    ''' </summary>
    Private Const BrowserUserAgent As String =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36 PreludeWebRunner"

    Private Const RequestTimeoutSeconds As Integer = 20
    ''' <summary>Largest page downloaded (bigger pages are cut off at this size).</summary>
    Private Const MaxDownloadBytes As Integer = 2 * 1024 * 1024
    ''' <summary>Most redirects followed for one page (each hop is safety-checked).</summary>
    Private Const MaxRedirects As Integer = 5
    Private Const DownloadBufferBytes As Integer = 16384
    ''' <summary>Hard limits on what the settings may ask for.</summary>
    Public Const MinimumResults As Integer = 1
    Public Const MaximumResults As Integer = 10
    Public Const MinimumPageCharacters As Integer = 1000
    Public Const MaximumPageCharacters As Integer = 50000

    ''' <summary>Content types that can be read as text.</summary>
    Private Shared ReadOnly ReadableMediaTypes As String() =
        {"text/html", "application/xhtml+xml", "text/plain", "text/markdown", "application/json", "text/xml", "application/xml"}

#End Region

#Region "HTML patterns"

    Private Shared ReadOnly HtmlRegexTimeout As TimeSpan = TimeSpan.FromSeconds(2)

    ' DuckDuckGo results page: each result title is <a class="result__a" href="...">title</a>,
    ' followed by <a class="result__snippet" ...>snippet</a>.
    Private Shared ReadOnly DuckDuckGoTitlePattern As New Regex("<a\b[^>]*class=""result__a""[^>]*>(?<title>.*?)</a>",
                                                                RegexOptions.Singleline Or RegexOptions.IgnoreCase, HtmlRegexTimeout)
    Private Shared ReadOnly DuckDuckGoSnippetPattern As New Regex("class=""result__snippet""[^>]*>(?<snippet>.*?)</(?:a|div)>",
                                                                  RegexOptions.Singleline Or RegexOptions.IgnoreCase, HtmlRegexTimeout)
    Private Shared ReadOnly HrefPattern As New Regex("href=""(?<href>[^""]*)""", RegexOptions.IgnoreCase, HtmlRegexTimeout)
    ''' <summary>DuckDuckGo wraps result links as "//duckduckgo.com/l/?uddg=REAL-URL&amp;...".</summary>
    Private Shared ReadOnly DuckDuckGoRedirectPattern As New Regex("[?&]uddg=(?<target>[^&]+)", RegexOptions.IgnoreCase, HtmlRegexTimeout)

    ' Page-to-text conversion.
    Private Shared ReadOnly InvisibleBlockPattern As New Regex("<(script|style|noscript|svg|template|head|iframe)\b.*?</\1\s*>",
                                                               RegexOptions.Singleline Or RegexOptions.IgnoreCase, HtmlRegexTimeout)
    Private Shared ReadOnly CommentPattern As New Regex("<!--.*?-->", RegexOptions.Singleline, HtmlRegexTimeout)
    Private Shared ReadOnly PageTitlePattern As New Regex("<title[^>]*>(?<title>.*?)</title>",
                                                          RegexOptions.Singleline Or RegexOptions.IgnoreCase, HtmlRegexTimeout)
    Private Shared ReadOnly LineBreakTagPattern As New Regex("<(br|/p|/div|/h[1-6]|/tr|/section|/article|/header|/footer|/ul|/ol|/table|/blockquote|/pre|hr)\b[^>]*>",
                                                             RegexOptions.IgnoreCase, HtmlRegexTimeout)
    Private Shared ReadOnly ListItemTagPattern As New Regex("<li\b[^>]*>", RegexOptions.IgnoreCase, HtmlRegexTimeout)
    Private Shared ReadOnly AnyTagPattern As New Regex("<[^>]+>", RegexOptions.None, HtmlRegexTimeout)
    Private Shared ReadOnly SpacesPattern As New Regex("[ \t ]+", RegexOptions.None, HtmlRegexTimeout)
    Private Shared ReadOnly BlankLinesPattern As New Regex("\n{3,}", RegexOptions.None, HtmlRegexTimeout)

#End Region

    ''' <summary>Web client for search providers (follows normal HTTP redirects such as http -> https).</summary>
    Private Shared ReadOnly searchHttpClient As HttpClient = CreateHttpClient(allowAutoRedirect:=True)

    ''' <summary>Web client for fetching arbitrary pages (redirects are followed by hand so each hop is safety-checked).</summary>
    Private Shared ReadOnly pageFetchHttpClient As HttpClient = CreateHttpClient(allowAutoRedirect:=False)

    ''' <summary>The settings in use (provider, key, limits).</summary>
    Private ReadOnly webSettings As AppSettings

    Public Sub New(settings As AppSettings)
        webSettings = settings
    End Sub

    Private Shared Function CreateHttpClient(allowAutoRedirect As Boolean) As HttpClient
        Dim handler As New HttpClientHandler() With {
            .AllowAutoRedirect = allowAutoRedirect,
            .MaxAutomaticRedirections = MaxRedirects,
            .AutomaticDecompression = DecompressionMethods.GZip Or DecompressionMethods.Deflate
        }
        Dim client As New HttpClient(handler) With {.Timeout = TimeSpan.FromSeconds(RequestTimeoutSeconds)}
        client.DefaultRequestHeaders.UserAgent.ParseAdd(BrowserUserAgent)
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-GB,en;q=0.9")
        Return client
    End Function

#Region "Search"

    ''' <summary>Searches with the configured provider. Throws with a readable message on failure.</summary>
    Public Async Function SearchAsync(query As String, cancellation As CancellationToken) As Task(Of List(Of WebSearchResult))
        If String.IsNullOrWhiteSpace(query) Then Throw New ArgumentException("The search query is empty.")
        Dim maxResults = Math.Min(Math.Max(webSettings.WebSearchMaxResults, MinimumResults), MaximumResults)

        Select Case webSettings.WebSearchProvider
            Case BraveProviderId
                Return Await SearchBraveAsync(query.Trim(), maxResults, cancellation)
            Case SearxngProviderId
                Return Await SearchSearxngAsync(query.Trim(), maxResults, cancellation)
            Case Else
                Return Await SearchDuckDuckGoAsync(query.Trim(), maxResults, cancellation)
        End Select
    End Function

    ''' <summary>DuckDuckGo's plain-HTML results page (no key needed).</summary>
    Private Async Function SearchDuckDuckGoAsync(query As String, maxResults As Integer, cancellation As CancellationToken) As Task(Of List(Of WebSearchResult))
        Dim html As String
        Using form As New FormUrlEncodedContent({New KeyValuePair(Of String, String)("q", query)})
            Using response = Await searchHttpClient.PostAsync(DuckDuckGoHtmlUrl, form, cancellation)
                If Not response.IsSuccessStatusCode Then
                    Throw New InvalidOperationException("DuckDuckGo answered " & CInt(response.StatusCode) & " " & response.ReasonPhrase &
                                                        ". It may be limiting searches - wait a few minutes or switch provider.")
                End If
                html = Await response.Content.ReadAsStringAsync()
            End Using
        End Using

        Dim results As New List(Of WebSearchResult)()
        Dim titleMatches = DuckDuckGoTitlePattern.Matches(html)

        For index = 0 To titleMatches.Count - 1
            Dim titleMatch = titleMatches(index)
            Dim openingTag = titleMatch.Value.Substring(0, titleMatch.Value.IndexOf(">"c) + 1)
            Dim hrefMatch = HrefPattern.Match(openingTag)
            If Not hrefMatch.Success Then Continue For

            Dim resultUrl = ResolveDuckDuckGoLink(WebUtility.HtmlDecode(hrefMatch.Groups("href").Value))
            ' Skip adverts and anything unusable.
            If String.IsNullOrEmpty(resultUrl) OrElse resultUrl.IndexOf("duckduckgo.com/y.js", StringComparison.OrdinalIgnoreCase) >= 0 Then Continue For
            If results.Any(Function(existing) existing.Url = resultUrl) Then Continue For

            ' The snippet sits between this title and the next one.
            Dim segmentEnd = If(index + 1 < titleMatches.Count, titleMatches(index + 1).Index, html.Length)
            Dim segment = html.Substring(titleMatch.Index + titleMatch.Length, segmentEnd - (titleMatch.Index + titleMatch.Length))
            Dim snippetMatch = DuckDuckGoSnippetPattern.Match(segment)

            results.Add(New WebSearchResult With {
                .Title = CleanHtmlFragment(titleMatch.Groups("title").Value),
                .Url = resultUrl,
                .Snippet = If(snippetMatch.Success, CleanHtmlFragment(snippetMatch.Groups("snippet").Value), String.Empty)
            })
            If results.Count >= maxResults Then Exit For
        Next

        ' Check DuckDuckGo's actual challenge markup (not bare words, which may appear in the search query itself).
        If results.Count = 0 AndAlso (html.IndexOf("anomaly-modal", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                      html.IndexOf("anomaly.js", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                      html.IndexOf("cc=botnet", StringComparison.OrdinalIgnoreCase) >= 0) Then
            Throw New InvalidOperationException("DuckDuckGo asked for a robot check (too many searches in a short time). " &
                                                "Wait a few minutes, or switch to Brave or SearXNG in Web Access settings.")
        End If
        Return results
    End Function

    ''' <summary>Turns DuckDuckGo's redirect link into the real address.</summary>
    Private Shared Function ResolveDuckDuckGoLink(link As String) As String
        Dim redirect = DuckDuckGoRedirectPattern.Match(link)
        If redirect.Success Then
            Try
                Return Uri.UnescapeDataString(redirect.Groups("target").Value)
            Catch ex As UriFormatException
                Return redirect.Groups("target").Value
            End Try
        End If
        If link.StartsWith("//", StringComparison.Ordinal) Then Return "https:" & link
        Return link
    End Function

    ''' <summary>Brave Search API (JSON).</summary>
    Private Async Function SearchBraveAsync(query As String, maxResults As Integer, cancellation As CancellationToken) As Task(Of List(Of WebSearchResult))
        If String.IsNullOrWhiteSpace(webSettings.BraveApiKey) Then
            Throw New InvalidOperationException("No Brave Search API key is set (Advanced Settings > Web Access).")
        End If

        Dim requestUrl = BraveSearchUrl & "?q=" & Uri.EscapeDataString(query) & "&count=" & maxResults
        Using request As New HttpRequestMessage(HttpMethod.Get, requestUrl)
            request.Headers.Accept.ParseAdd("application/json")
            Try
                request.Headers.Add(BraveKeyHeader, webSettings.BraveApiKey.Trim())
            Catch ex As FormatException
                Throw New InvalidOperationException("The Brave Search API key contains invalid characters - check it under Advanced Settings > Web Access.")
            End Try
            Using response = Await searchHttpClient.SendAsync(request, cancellation)
                If Not response.IsSuccessStatusCode Then
                    Throw New InvalidOperationException("Brave Search answered " & CInt(response.StatusCode) & " " & response.ReasonPhrase &
                                                        " - check the API key and your plan's limits.")
                End If
                Dim root = ParseJsonObject(Await response.Content.ReadAsStringAsync(), "Brave Search")
                Dim webSection = TryCast(GetJsonValue(root, "web"), Dictionary(Of String, Object))
                Return ReadJsonResults(GetJsonValue(webSection, "results"), "title", "url", "description", maxResults)
            End Using
        End Using
    End Function

    ''' <summary>A SearXNG instance's JSON results.</summary>
    Private Async Function SearchSearxngAsync(query As String, maxResults As Integer, cancellation As CancellationToken) As Task(Of List(Of WebSearchResult))
        If String.IsNullOrWhiteSpace(webSettings.SearxngUrl) Then
            Throw New InvalidOperationException("No SearXNG address is set (Advanced Settings > Web Access).")
        End If

        Dim baseUri As Uri = Nothing
        If Not Uri.TryCreate(webSettings.SearxngUrl.Trim(), UriKind.Absolute, baseUri) OrElse
           (baseUri.Scheme <> Uri.UriSchemeHttp AndAlso baseUri.Scheme <> Uri.UriSchemeHttps) Then
            Throw New InvalidOperationException("The SearXNG address '" & webSettings.SearxngUrl & "' must start with http:// or https://.")
        End If

        Dim requestUrl = webSettings.SearxngUrl.Trim().TrimEnd("/"c) & "/search?format=json&q=" & Uri.EscapeDataString(query)
        Using response = Await searchHttpClient.GetAsync(requestUrl, cancellation)
            If response.StatusCode = HttpStatusCode.Forbidden Then
                Throw New InvalidOperationException("SearXNG refused JSON output. Add 'json' to search > formats in its settings.yml.")
            End If
            If Not response.IsSuccessStatusCode Then
                Throw New InvalidOperationException("SearXNG answered " & CInt(response.StatusCode) & " " & response.ReasonPhrase & ".")
            End If
            Dim root = ParseJsonObject(Await response.Content.ReadAsStringAsync(), "SearXNG")
            Return ReadJsonResults(GetJsonValue(root, "results"), "title", "url", "content", maxResults)
        End Using
    End Function

    ''' <summary>Text block given to the model for a search.</summary>
    Public Shared Function FormatResults(query As String, results As List(Of WebSearchResult)) As String
        Dim text As New StringBuilder()
        text.AppendLine("Web search results for """ & query & """ (searched " & DateTime.Now.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture) & "):")
        If results.Count = 0 Then
            text.AppendLine("No results found. Try different or fewer words.")
            Return text.ToString()
        End If

        For index = 0 To results.Count - 1
            Dim result = results(index)
            text.AppendLine()
            text.AppendLine((index + 1) & ". " & result.Title)
            text.AppendLine("   " & result.Url)
            If Not String.IsNullOrEmpty(result.Snippet) Then text.AppendLine("   " & result.Snippet)
        Next
        text.AppendLine()
        text.AppendLine("To read a result in full, call the page-fetch tool with its URL.")
        Return text.ToString()
    End Function

#End Region

#Region "Page fetch"

    ''' <summary>
    ''' Downloads a page and returns readable text (title, final address, then the text),
    ''' cut to the configured length. Throws with a readable message on failure.
    ''' </summary>
    Public Async Function FetchPageTextAsync(address As String, cancellation As CancellationToken) As Task(Of String)
        Dim currentUri = ValidateWebAddress(address)

        ' HttpClient.Timeout only covers response headers when using ResponseHeadersRead, so enforce an
        ' overall time limit covering both headers and body streaming across all redirect hops.
        Using timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellation)
            timeoutSource.CancelAfter(TimeSpan.FromSeconds(RequestTimeoutSeconds))
            Dim effectiveToken = timeoutSource.Token

            Try
                For redirectCount = 0 To MaxRedirects
                    Await EnsureAddressIsAllowedAsync(currentUri)

                    Using response = Await pageFetchHttpClient.GetAsync(currentUri, HttpCompletionOption.ResponseHeadersRead, effectiveToken)
                        ' Follow redirects one hop at a time so every destination is checked too.
                        If IsRedirect(response.StatusCode) AndAlso response.Headers.Location IsNot Nothing Then
                            Dim nextUri = If(response.Headers.Location.IsAbsoluteUri, response.Headers.Location, New Uri(currentUri, response.Headers.Location))
                            currentUri = ValidateWebAddress(nextUri.ToString())
                            Continue For
                        End If

                        If Not response.IsSuccessStatusCode Then
                            Throw New InvalidOperationException("The page answered " & CInt(response.StatusCode) & " " & response.ReasonPhrase & ".")
                        End If

                        Dim mediaType = If(response.Content.Headers.ContentType Is Nothing, "text/html", response.Content.Headers.ContentType.MediaType)
                        If Not ReadableMediaTypes.Any(Function(readable) String.Equals(readable, mediaType, StringComparison.OrdinalIgnoreCase)) Then
                            Throw New InvalidOperationException("That address is a '" & mediaType & "' file, which can't be read as text.")
                        End If

                        Dim bodyText = Await ReadLimitedTextAsync(response, effectiveToken)
                        Dim isHtml = mediaType.IndexOf("html", StringComparison.OrdinalIgnoreCase) >= 0
                        Dim pageTitle = If(isHtml, ExtractTitle(bodyText), String.Empty)
                        Dim readableText = If(isHtml, HtmlToText(bodyText), bodyText.Trim())

                        Dim limit = Math.Min(Math.Max(webSettings.WebPageMaxCharacters, MinimumPageCharacters), MaximumPageCharacters)
                        Dim wasCut = readableText.Length > limit
                        If wasCut Then readableText = readableText.Substring(0, limit)

                        Dim result As New StringBuilder()
                        If pageTitle.Length > 0 Then result.AppendLine("Title: " & pageTitle)
                        result.AppendLine("URL: " & currentUri.ToString())
                        result.AppendLine()
                        result.AppendLine(readableText)
                        If wasCut Then result.AppendLine().AppendLine("[Page text cut off at " & limit & " characters.]")
                        Return result.ToString()
                    End Using
                Next
            Catch ex As OperationCanceledException When Not cancellation.IsCancellationRequested
                Throw New TimeoutException("The page took too long to respond (timed out after " & RequestTimeoutSeconds & " seconds).")
            End Try
        End Using

        Throw New InvalidOperationException("Too many redirects.")
    End Function

    ''' <summary>Only full http:// or https:// addresses are accepted.</summary>
    Private Shared Function ValidateWebAddress(address As String) As Uri
        Dim parsed As Uri = Nothing
        If String.IsNullOrWhiteSpace(address) OrElse Not Uri.TryCreate(address.Trim(), UriKind.Absolute, parsed) OrElse
           (parsed.Scheme <> Uri.UriSchemeHttp AndAlso parsed.Scheme <> Uri.UriSchemeHttps) Then
            Throw New ArgumentException("'" & address & "' is not a web address (it must start with http:// or https://).")
        End If
        Return parsed
    End Function

    Private Shared Function IsRedirect(status As HttpStatusCode) As Boolean
        Dim code = CInt(status)
        Return code = 301 OrElse code = 302 OrElse code = 303 OrElse code = 307 OrElse code = 308
    End Function

    ''' <summary>Reads at most MaxDownloadBytes and decodes it with the page's character set.</summary>
    Private Shared Async Function ReadLimitedTextAsync(response As HttpResponseMessage, cancellation As CancellationToken) As Task(Of String)
        Dim bytes As Byte()
        Using source = Await response.Content.ReadAsStreamAsync()
            Using memory As New MemoryStream()
                Dim buffer(DownloadBufferBytes - 1) As Byte
                Do
                    Dim bytesRead = Await source.ReadAsync(buffer, 0, buffer.Length, cancellation)
                    If bytesRead = 0 Then Exit Do
                    memory.Write(buffer, 0, bytesRead)
                    If memory.Length >= MaxDownloadBytes Then Exit Do
                Loop
                bytes = memory.ToArray()
            End Using
        End Using

        Dim textEncoding As Encoding = Encoding.UTF8
        Dim charset = If(response.Content.Headers.ContentType Is Nothing, Nothing, response.Content.Headers.ContentType.CharSet)
        If Not String.IsNullOrWhiteSpace(charset) Then
            Try
                textEncoding = Encoding.GetEncoding(charset.Trim(""""c))
            Catch ex As ArgumentException
                ' Unknown character set name - fall back to UTF-8.
            End Try
        End If
        Return textEncoding.GetString(bytes)
    End Function

#End Region

#Region "Private network protection"

    ''' <summary>
    ''' Refuses addresses on this PC or the local network unless the user has allowed them.
    ''' The host name is looked up so names that point at private addresses are caught too.
    ''' </summary>
    Private Async Function EnsureAddressIsAllowedAsync(target As Uri) As Task
        If webSettings.WebAllowPrivateAddresses Then Return

        Dim addresses As IPAddress()
        Dim literalAddress As IPAddress = Nothing
        If IPAddress.TryParse(target.Host.Trim("["c, "]"c), literalAddress) Then
            addresses = {literalAddress}
        Else
            Try
                addresses = Await Dns.GetHostAddressesAsync(target.Host)
            Catch ex As SocketException
                Throw New InvalidOperationException("Couldn't find the website '" & target.Host & "'.")
            End Try
        End If

        If addresses.Any(Function(candidate) IsPrivateAddress(candidate)) Then
            Throw New InvalidOperationException("Blocked: " & target.Host & " is on this PC or your local network. " &
                                                "(This can be allowed in Advanced Settings > Web Access.)")
        End If
    End Function

    ''' <summary>True for loopback, private, link-local, multicast, broadcast and similar non-internet addresses.</summary>
    Private Shared Function IsPrivateAddress(address As IPAddress) As Boolean
        If IPAddress.IsLoopback(address) Then Return True
        If address.Equals(IPAddress.Any) OrElse address.Equals(IPAddress.Broadcast) OrElse
           address.Equals(IPAddress.IPv6Any) OrElse address.Equals(IPAddress.IPv6None) Then
            Return True
        End If

        If address.IsIPv4MappedToIPv6 Then address = address.MapToIPv4()

        If address.AddressFamily = AddressFamily.InterNetwork Then
            Dim octets = address.GetAddressBytes()
            Dim first = octets(0)
            Dim second = octets(1)
            Dim isThisNetwork = (first = 0)                                                  ' 0.0.0.0/8
            Dim isLoopbackRange = (first = 127)                                              ' 127.0.0.0/8
            Dim isPrivateClassA = (first = 10)                                               ' 10.0.0.0/8
            Dim isPrivateClassB = (first = 172 AndAlso second >= 16 AndAlso second <= 31)    ' 172.16.0.0/12
            Dim isPrivateClassC = (first = 192 AndAlso second = 168)                         ' 192.168.0.0/16
            Dim isLinkLocal = (first = 169 AndAlso second = 254)                             ' 169.254.0.0/16
            Dim isCarrierNat = (first = 100 AndAlso second >= 64 AndAlso second <= 127)      ' 100.64.0.0/10
            Dim isBenchmark = (first = 198 AndAlso (second = 18 OrElse second = 19))         ' 198.18.0.0/15
            Dim isMulticastOrReserved = (first >= 224)                                       ' 224.0.0.0/4 + 240.0.0.0/4
            Return isThisNetwork OrElse isLoopbackRange OrElse isPrivateClassA OrElse isPrivateClassB OrElse
                   isPrivateClassC OrElse isLinkLocal OrElse isCarrierNat OrElse isBenchmark OrElse isMulticastOrReserved
        End If

        If address.AddressFamily = AddressFamily.InterNetworkV6 Then
            ' fc00::/7 = "unique local" addresses (the IPv6 version of 192.168.x.x); ff00::/8 = multicast.
            Dim firstByte = address.GetAddressBytes()(0)
            Dim isUniqueLocal = (firstByte And &HFE) = &HFC
            Dim isMulticast = (firstByte = &HFF)
            Return address.IsIPv6LinkLocal OrElse address.IsIPv6SiteLocal OrElse isUniqueLocal OrElse isMulticast
        End If

        Return False
    End Function

#End Region

#Region "Text helpers"

    ''' <summary>Strips tags and decodes entities in a short HTML fragment (titles, snippets).</summary>
    Private Shared Function CleanHtmlFragment(fragment As String) As String
        If String.IsNullOrEmpty(fragment) Then Return String.Empty
        Try
            Dim withoutTags = AnyTagPattern.Replace(fragment, String.Empty)
            Return SpacesPattern.Replace(WebUtility.HtmlDecode(withoutTags), " ").Trim()
        Catch ex As RegexMatchTimeoutException
            Return WebUtility.HtmlDecode(fragment).Trim()
        End Try
    End Function

    Private Shared Function ExtractTitle(html As String) As String
        Try
            Dim match = PageTitlePattern.Match(html)
            Return If(match.Success, CleanHtmlFragment(match.Groups("title").Value), String.Empty)
        Catch ex As RegexMatchTimeoutException
            Return String.Empty
        End Try
    End Function

    ''' <summary>Turns a whole HTML page into readable plain text, keeping paragraph / list breaks.</summary>
    Public Shared Function HtmlToText(html As String) As String
        Try
            Dim text = CommentPattern.Replace(html, String.Empty)
            text = InvisibleBlockPattern.Replace(text, String.Empty)
            text = ListItemTagPattern.Replace(text, vbLf & "- ")
            text = LineBreakTagPattern.Replace(text, vbLf)
            text = AnyTagPattern.Replace(text, " ")
            text = WebUtility.HtmlDecode(text)

            ' Tidy every line, then squeeze runs of blank lines down to one.
            Dim rawLines = text.Replace(vbCr, String.Empty).Split(ControlChars.Lf)
            Dim tidyLines = rawLines.Select(Function(line) SpacesPattern.Replace(line, " ").Trim())
            text = String.Join(vbLf, tidyLines)
            text = BlankLinesPattern.Replace(text, vbLf & vbLf)
            Return text.Trim()
        Catch ex As RegexMatchTimeoutException
            Throw New InvalidOperationException("The page's HTML was too complex to turn into plain text.")
        End Try
    End Function

#End Region

#Region "JSON helpers (Brave / SearXNG)"

    Private Shared Function ParseJsonObject(json As String, providerName As String) As Dictionary(Of String, Object)
        Try
            Dim serializer As New JavaScriptSerializer() With {.MaxJsonLength = Integer.MaxValue}
            Dim parsed = TryCast(serializer.DeserializeObject(json), Dictionary(Of String, Object))
            If parsed Is Nothing Then
                Throw New InvalidOperationException(providerName & " didn't return a valid JSON object.")
            End If
            Return parsed
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            Throw New InvalidOperationException(providerName & " didn't return readable JSON (" & ex.Message & ").")
        End Try
    End Function

    Private Shared Function GetJsonValue(container As Dictionary(Of String, Object), key As String) As Object
        If container Is Nothing Then Return Nothing
        Dim value As Object = Nothing
        Return If(container.TryGetValue(key, value), value, Nothing)
    End Function

    Private Shared Function GetJsonString(container As Dictionary(Of String, Object), key As String) As String
        Return TryCast(GetJsonValue(container, key), String)
    End Function

    ''' <summary>Reads a JSON array of result objects using the given field names.</summary>
    Private Shared Function ReadJsonResults(items As Object, titleKey As String, urlKey As String, snippetKey As String,
                                            maxResults As Integer) As List(Of WebSearchResult)
        Dim results As New List(Of WebSearchResult)()
        Dim itemArray = TryCast(items, Object())
        If itemArray Is Nothing Then Return results

        For Each item In itemArray
            Dim fields = TryCast(item, Dictionary(Of String, Object))
            Dim resultUrl = GetJsonString(fields, urlKey)
            If String.IsNullOrEmpty(resultUrl) Then Continue For
            Dim rawTitle = GetJsonString(fields, titleKey)
            Dim rawSnippet = GetJsonString(fields, snippetKey)
            results.Add(New WebSearchResult With {
                .Title = CleanHtmlFragment(If(String.IsNullOrEmpty(rawTitle), resultUrl, rawTitle)),
                .Url = resultUrl,
                .Snippet = CleanHtmlFragment(If(rawSnippet, String.Empty))
            })
            If results.Count >= maxResults Then Exit For
        Next
        Return results
    End Function

#End Region

End Class
