' =====================================================================
'  ServerArgumentsBuilder.vb
'  ---------------------------------------------------------------------
'  Turns the Advanced Settings (LaunchSettings) into the llama-server
'  command line.
'
'  Two safety measures, because llama.cpp's options change between
'  versions:
'    * Only settings the user actually set are passed (blank = llama.cpp
'      decides), keeping the command short and predictable.
'    * ServerCapabilities reads "llama-server --help" once, and any option
'      the installed version doesn't know is left out (and listed in the
'      Server Log) instead of making llama-server refuse to start.
' =====================================================================

Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions

#Region "Capabilities (which options the installed llama-server understands)"

Public Class ServerCapabilities

    ''' <summary>Finds every "-x" / "--long-option" word in the help text.</summary>
    Private Shared ReadOnly OptionNamePattern As New Regex("(?<![\w-])(--?[A-Za-z][\w-]*)")
    Private Const HelpTimeoutMilliseconds As Integer = 15000
    Private Const HelpArgument As String = "--help"

    ''' <summary>Results remembered per exe path + modified time, so --help only runs once per install.</summary>
    Private Shared ReadOnly detectedByExe As New Dictionary(Of String, ServerCapabilities)(StringComparer.OrdinalIgnoreCase)

    Private ReadOnly knownOptions As New HashSet(Of String)(StringComparer.Ordinal)

    ''' <summary>False if the help text couldn't be read; then every option is assumed supported.</summary>
    Public ReadOnly Property WasDetected As Boolean

    Private Sub New(helpText As String)
        If String.IsNullOrWhiteSpace(helpText) Then Return
        For Each match As Match In OptionNamePattern.Matches(helpText)
            knownOptions.Add(match.Groups(1).Value)
        Next
        ' Treat it as detected only if the output really looked like llama.cpp's option list.
        WasDetected = knownOptions.Contains("--port") OrElse knownOptions.Contains("--model")
    End Sub

    ''' <summary>Runs "llama-server --help" (or reuses an earlier result). Call from a background task.</summary>
    Public Shared Function Detect(serverExePath As String) As ServerCapabilities
        Dim lastWriteTicks As Long = 0
        Try
            lastWriteTicks = File.GetLastWriteTimeUtc(serverExePath).Ticks
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
        End Try

        Dim cacheKey = serverExePath & "|" & lastWriteTicks.ToString(CultureInfo.InvariantCulture)
        SyncLock detectedByExe
            Dim cached As ServerCapabilities = Nothing
            If detectedByExe.TryGetValue(cacheKey, cached) Then Return cached
        End SyncLock

        Dim helpText As String
        Try
            helpText = LlamaCppInstaller.RunAndCaptureOutput(serverExePath, HelpArgument, HelpTimeoutMilliseconds)
        Catch ex As Exception
            Debug.WriteLine("Could not read llama-server --help: " & ex.Message)
            helpText = String.Empty
        End Try

        Dim result As New ServerCapabilities(helpText)
        ' Only cache successful detections so a transient lock / timeout doesn't disable checking for the rest of the session.
        If result.WasDetected Then
            SyncLock detectedByExe
                detectedByExe(cacheKey) = result
            End SyncLock
        End If
        Return result
    End Function

    ''' <summary>The first of the given spellings this llama-server understands, or Nothing if none.
    ''' (If detection failed, the first spelling is returned and trusted.)</summary>
    Public Function FirstSupported(optionNames As String()) As String
        If Not WasDetected Then Return optionNames(0)
        Return optionNames.FirstOrDefault(Function(name) knownOptions.Contains(name))
    End Function

End Class

#End Region

#Region "Result"

''' <summary>The finished command line plus anything that had to be left out.</summary>
Public Class ServerLaunchPlan
    ''' <summary>Arguments exactly as llama-server will receive them (unquoted).</summary>
    Public Property Arguments As New List(Of String)()
    ''' <summary>Settings left out because this llama.cpp version doesn't support them.</summary>
    Public Property SkippedSettings As New List(Of String)()
    ''' <summary>True if Web Access was requested but this llama.cpp version can't load tool servers.</summary>
    Public Property WebAccessUnsupported As Boolean
    ''' <summary>
    ''' True if a Broadcast password was requested but this llama.cpp version has no API-key option.
    ''' The model must then NOT be started, or it would be open to the whole network.
    ''' </summary>
    Public Property PasswordUnsupported As Boolean
    ''' <summary>Arguments joined and quoted for Windows' command line.</summary>
    Public ReadOnly Property CommandLine As String
        Get
            Return String.Join(" ", Arguments.Select(Function(argument) ServerArgumentsBuilder.QuoteArgument(argument)))
        End Get
    End Property
    ''' <summary>Command line safe to print in the Server Log (any plain-text --api-key value is masked).</summary>
    Public ReadOnly Property MaskedCommandLine As String
        Get
            Dim displayArguments As New List(Of String)(Arguments.Count)
            Dim maskNext = False
            For Each argument In Arguments
                If maskNext Then
                    displayArguments.Add("********")
                    maskNext = False
                Else
                    displayArguments.Add(ServerArgumentsBuilder.QuoteArgument(argument))
                    If String.Equals(argument, "--api-key", StringComparison.OrdinalIgnoreCase) Then maskNext = True
                End If
            Next
            Return String.Join(" ", displayArguments)
        End Get
    End Property
End Class

#End Region

Public NotInheritable Class ServerArgumentsBuilder

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>Numbers are always written with "." and without needless zeros (0.80 -> "0.8", 40.0 -> "40").</summary>
    Private Const NumberFormat As String = "0.########"

    ''' <summary>Key llama-server's chat page uses for its default system message.</summary>
    Private Const WebUiSystemMessageKey As String = "systemMessage"

    ''' <summary>
    ''' How long llama-server waits for one web tool call (search or page fetch) before giving up.
    ''' Allows for a slow site plus a few redirects.
    ''' </summary>
    Private Const WebToolTimeoutMilliseconds As Integer = 45000
    Private Const McpServersConfigOption As String = "--mcp-servers-config"
    Private Const ApiKeyFileOption As String = "--api-key-file"
    Private Const ApiKeyOption As String = "--api-key"

    ''' <summary>
    ''' Builds the full llama-server command line.
    ''' </summary>
    ''' <param name="settings">Advanced Settings values.</param>
    ''' <param name="model">Model to load.</param>
    ''' <param name="host">Address to listen on.</param>
    ''' <param name="port">Port to listen on.</param>
    ''' <param name="capabilities">What the installed llama-server understands.</param>
    ''' <param name="webUiConfigPath">Where to write the chat page's config (system prompt).</param>
    ''' <param name="enableWebAccess">Give the model Prelude's web search / page fetch tools.</param>
    ''' <param name="apiKey">Password every request must include (Broadcast); empty = no password.</param>
    Public Shared Function Build(settings As LaunchSettings, model As ModelEntry, host As String, port As Integer,
                                 capabilities As ServerCapabilities, webUiConfigPath As String,
                                 enableWebAccess As Boolean, apiKey As String) As ServerLaunchPlan
        Dim plan As New ServerLaunchPlan()
        Dim builder As New ArgumentList(plan, capabilities)

        ' --- Always passed: what to load and where to listen ---
        builder.AddText({"--model", "-m"}, model.FullPath)
        builder.AddText({"--host"}, host)
        builder.AddNumber({"--port"}, port)
        AddApiKey(plan, builder, capabilities, apiKey)

        ' --- Hardware & performance ---
        ' Vision: only when the user has it switched on and a vision file sits next to the model.
        If settings.LoadVisionProjector Then
            Dim visionProjectorPath = ModelCatalog.ChooseVisionProjector(model, settings.VisionProjectorFile)
            If Not String.IsNullOrEmpty(visionProjectorPath) Then builder.AddText({"--mmproj", "-mm"}, visionProjectorPath)
        End If
        builder.AddNumber({"--ctx-size", "-c"}, settings.ContextSize)
        AddGpuLayers(builder, settings)
        builder.AddNumber({"--threads", "-t"}, settings.Threads)
        builder.AddNumber({"--threads-batch", "-tb"}, settings.ThreadsBatch)
        builder.AddNumber({"--batch-size", "-b"}, settings.BatchSize)
        builder.AddNumber({"--ubatch-size", "-ub"}, settings.MicroBatchSize)
        builder.AddText({"--flash-attn", "-fa"}, settings.FlashAttention)
        builder.AddText({"--cache-type-k", "-ctk"}, settings.CacheTypeK)
        builder.AddText({"--cache-type-v", "-ctv"}, settings.CacheTypeV)
        builder.AddText({"--split-mode", "-sm"}, settings.SplitMode)
        builder.AddText({"--tensor-split", "-ts"}, settings.TensorSplit)
        builder.AddNumber({"--main-gpu", "-mg"}, settings.MainGpu)
        builder.AddNumber({"--n-cpu-moe", "-ncmoe"}, settings.CpuMoeLayers)
        builder.AddSwitch({"--no-mmap"}, Not settings.UseMmap)
        builder.AddSwitch({"--mlock"}, settings.UseMlock)

        ' --- Sampling ---
        builder.AddNumber({"--temp", "--temperature"}, settings.Temperature)
        builder.AddNumber({"--top-k"}, settings.TopK)
        builder.AddNumber({"--top-p"}, settings.TopP)
        builder.AddNumber({"--min-p"}, settings.MinP)
        builder.AddNumber({"--typical", "--typical-p"}, settings.TypicalP)
        builder.AddNumber({"--top-nsigma", "--top-n-sigma"}, settings.TopNSigma)
        builder.AddNumber({"--xtc-probability"}, settings.XtcProbability)
        builder.AddNumber({"--xtc-threshold"}, settings.XtcThreshold)
        builder.AddText({"--mirostat"}, settings.Mirostat)
        builder.AddNumber({"--mirostat-lr"}, settings.MirostatLearningRate)
        builder.AddNumber({"--mirostat-ent"}, settings.MirostatEntropy)
        builder.AddNumber({"--dynatemp-range"}, settings.DynamicTemperatureRange)
        builder.AddNumber({"--dynatemp-exp"}, settings.DynamicTemperatureExponent)

        ' --- Repetition & penalties ---
        builder.AddNumber({"--repeat-penalty"}, settings.RepeatPenalty)
        builder.AddNumber({"--repeat-last-n"}, settings.RepeatLastN)
        builder.AddNumber({"--presence-penalty"}, settings.PresencePenalty)
        builder.AddNumber({"--frequency-penalty"}, settings.FrequencyPenalty)
        builder.AddNumber({"--dry-multiplier"}, settings.DryMultiplier)
        builder.AddNumber({"--dry-base"}, settings.DryBase)
        builder.AddNumber({"--dry-allowed-length"}, settings.DryAllowedLength)
        builder.AddNumber({"--dry-penalty-last-n"}, settings.DryPenaltyLastN)

        ' --- Output & chat template ---
        builder.AddNumber({"--n-predict", "--predict", "-n"}, settings.MaxTokens)
        builder.AddNumber({"--seed", "-s"}, settings.Seed)
        builder.AddSwitch({"--ignore-eos"}, settings.IgnoreEos)
        builder.AddSwitch({"--context-shift"}, settings.ContextShift)
        builder.AddSwitch({"--no-jinja"}, Not settings.UseJinja)
        builder.AddText({"--chat-template"}, settings.ChatTemplate)
        builder.AddText({"--chat-template-kwargs"}, settings.ChatTemplateKwargs)
        builder.AddText({"--reasoning", "-rea"}, settings.Reasoning)
        builder.AddNumber({"--reasoning-budget"}, settings.ReasoningBudget)

        ' --- System prompt: handed to the chat page as its default system message ---
        If Not String.IsNullOrWhiteSpace(settings.SystemPrompt) Then
            WriteWebUiConfig(webUiConfigPath, settings.SystemPrompt)
            builder.AddText({"--webui-config-file", "--ui-config-file"}, webUiConfigPath)
        End If

        ' --- Web Access: llama-server starts Prelude's own web tool server (McpWebServer) ---
        If enableWebAccess Then
            McpWebServer.WriteServersConfig(AppPaths.McpServersConfigFile, WebToolTimeoutMilliseconds)
            builder.AddText({McpServersConfigOption}, AppPaths.McpServersConfigFile)
            plan.WebAccessUnsupported = Not plan.Arguments.Contains(McpServersConfigOption)
        End If

        Return plan
    End Function

    ''' <summary>
    ''' Adds the Broadcast password. Preferred: --api-key-file (the password stays off the command line,
    ''' which other programs on this PC can read). Older builds: --api-key. If neither exists the plan is
    ''' marked PasswordUnsupported so the caller refuses to start an unprotected server.
    ''' </summary>
    Private Shared Sub AddApiKey(plan As ServerLaunchPlan, builder As ArgumentList, capabilities As ServerCapabilities, apiKey As String)
        If String.IsNullOrWhiteSpace(apiKey) Then Return

        If capabilities.FirstSupported({ApiKeyFileOption}) IsNot Nothing Then
            File.WriteAllText(AppPaths.ApiKeyFile, apiKey.Trim() & Environment.NewLine, New UTF8Encoding(False))
            builder.AddText({ApiKeyFileOption}, AppPaths.ApiKeyFile)
        ElseIf capabilities.FirstSupported({ApiKeyOption}) IsNot Nothing Then
            builder.AddText({ApiKeyOption}, apiKey.Trim())
        Else
            plan.PasswordUnsupported = True
        End If
    End Sub

    ''' <summary>"auto"/"all" pass straight through; "custom" passes the number of layers.</summary>
    Private Shared Sub AddGpuLayers(builder As ArgumentList, settings As LaunchSettings)
        Dim gpuLayerOptionNames = {"--n-gpu-layers", "--gpu-layers", "-ngl"}
        Select Case settings.GpuLayersMode
            Case "auto", "all"
                builder.AddText(gpuLayerOptionNames, settings.GpuLayersMode)
            Case "custom"
                builder.AddNumber(gpuLayerOptionNames, settings.GpuLayers)
        End Select
    End Sub

    ''' <summary>Writes {"systemMessage": "..."} for llama-server's chat page.</summary>
    Private Shared Sub WriteWebUiConfig(configPath As String, systemPrompt As String)
        Dim json = "{" & Environment.NewLine &
                   "  " & JsonFile.ToJsonString(WebUiSystemMessageKey) & ": " & JsonFile.ToJsonString(systemPrompt) & Environment.NewLine &
                   "}"
        File.WriteAllText(configPath, json, New UTF8Encoding(False))
    End Sub

    ''' <summary>
    ''' Quotes one argument the way Windows programs expect (the Microsoft C runtime rules):
    ''' wrap in quotes if it has spaces or quotes, escape inner quotes with \ and double any
    ''' backslashes that come right before a quote. e.g. {"a":1} becomes "{\"a\":1}".
    ''' </summary>
    Public Shared Function QuoteArgument(argument As String) As String
        If String.IsNullOrEmpty(argument) Then Return """"""
        If argument.IndexOfAny({" "c, ControlChars.Tab, """"c}) < 0 Then Return argument

        Dim quoted As New StringBuilder("""")
        Dim pendingBackslashes = 0
        For Each character In argument
            If character = "\"c Then
                pendingBackslashes += 1
            ElseIf character = """"c Then
                quoted.Append("\"c, pendingBackslashes * 2 + 1).Append(""""c)
                pendingBackslashes = 0
            Else
                quoted.Append("\"c, pendingBackslashes).Append(character)
                pendingBackslashes = 0
            End If
        Next
        ' Backslashes before the closing quote must be doubled so they don't escape it.
        quoted.Append("\"c, pendingBackslashes * 2).Append(""""c)
        Return quoted.ToString()
    End Function

    ''' <summary>Formats a number for the command line.</summary>
    Friend Shared Function FormatOptionNumber(value As Double) As String
        Return value.ToString(NumberFormat, CultureInfo.InvariantCulture)
    End Function

#Region "Argument list helper"

    ''' <summary>Adds options to a plan, checking each against the server's capabilities.</summary>
    Private Class ArgumentList

        Private ReadOnly plan As ServerLaunchPlan
        Private ReadOnly capabilities As ServerCapabilities

        Public Sub New(targetPlan As ServerLaunchPlan, serverCapabilities As ServerCapabilities)
            plan = targetPlan
            capabilities = serverCapabilities
        End Sub

        ''' <summary>Adds "--option value" if the text isn't empty.</summary>
        Public Sub AddText(optionNames As String(), value As String)
            If String.IsNullOrWhiteSpace(value) Then Return
            AddOption(optionNames, value.Trim())
        End Sub

        ''' <summary>Adds "--option number" if a number is set.</summary>
        Public Sub AddNumber(optionNames As String(), value As Double?)
            If Not value.HasValue Then Return
            AddOption(optionNames, FormatOptionNumber(value.Value))
        End Sub

        ''' <summary>Adds a value-less switch such as "--mlock" when turned on.</summary>
        Public Sub AddSwitch(optionNames As String(), isOn As Boolean)
            If Not isOn Then Return
            AddOption(optionNames, Nothing)
        End Sub

        Private Sub AddOption(optionNames As String(), value As String)
            Dim supportedName = capabilities.FirstSupported(optionNames)
            If supportedName Is Nothing Then
                plan.SkippedSettings.Add(optionNames(0) & If(value Is Nothing, String.Empty, " " & value))
                Return
            End If
            plan.Arguments.Add(supportedName)
            If value IsNot Nothing Then plan.Arguments.Add(value)
        End Sub

    End Class

#End Region

End Class
