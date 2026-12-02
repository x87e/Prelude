' =====================================================================
'  LaunchSettings.vb
'  ---------------------------------------------------------------------
'  Everything on the Advanced Settings pages, i.e. how llama-server is
'  started. The pages are data-bound to an instance of this class.
'
'  Conventions
'    * Number settings are "Double?" : Nothing (blank box) = "don't pass
'      this option; let llama.cpp use its own default".
'    * Choice settings are strings  : "" = llama.cpp default.
'    * On/off settings are Booleans with the same default as llama.cpp.
'  ServerArgumentsBuilder turns this into the actual command line.
'
'  Marked <DataContract> so it can be saved in a model profile
'  (ModelProfile.vb): every <DataMember> property below is part of a
'  profile automatically, including ones added later.
' =====================================================================

Imports System.Globalization
Imports System.Reflection
Imports System.Runtime.Serialization

<DataContract>
Public Class LaunchSettings

#Region "System prompt"

    <DataMember(Name:="systemPrompt", EmitDefaultValue:=False)> Public Property SystemPrompt As String

#End Region

#Region "Hardware & performance"

    ''' <summary>Context window in tokens (-c). 0 = the model's trained maximum.</summary>
    <DataMember(Name:="contextSize", EmitDefaultValue:=False)> Public Property ContextSize As Double?
    ''' <summary>"" (llama.cpp default = auto), "auto", "all" or "custom" (then GpuLayers is used).</summary>
    <DataMember(Name:="gpuLayersMode", EmitDefaultValue:=False)> Public Property GpuLayersMode As String
    ''' <summary>Number of layers to put on the GPU (-ngl) when GpuLayersMode = "custom".</summary>
    <DataMember(Name:="gpuLayers", EmitDefaultValue:=False)> Public Property GpuLayers As Double?
    <DataMember(Name:="threads", EmitDefaultValue:=False)> Public Property Threads As Double?
    <DataMember(Name:="threadsBatch", EmitDefaultValue:=False)> Public Property ThreadsBatch As Double?
    <DataMember(Name:="batchSize", EmitDefaultValue:=False)> Public Property BatchSize As Double?
    <DataMember(Name:="ubatchSize", EmitDefaultValue:=False)> Public Property MicroBatchSize As Double?
    ''' <summary>"", "auto", "on", "off".</summary>
    <DataMember(Name:="flashAttention", EmitDefaultValue:=False)> Public Property FlashAttention As String
    ''' <summary>KV cache types: "", "f16", "q8_0", "q4_0", ...</summary>
    <DataMember(Name:="cacheTypeK", EmitDefaultValue:=False)> Public Property CacheTypeK As String
    <DataMember(Name:="cacheTypeV", EmitDefaultValue:=False)> Public Property CacheTypeV As String
    ''' <summary>"", "none", "layer", "row".</summary>
    <DataMember(Name:="splitMode", EmitDefaultValue:=False)> Public Property SplitMode As String
    ''' <summary>Comma-separated proportions, e.g. "3,1".</summary>
    <DataMember(Name:="tensorSplit", EmitDefaultValue:=False)> Public Property TensorSplit As String
    <DataMember(Name:="mainGpu", EmitDefaultValue:=False)> Public Property MainGpu As Double?
    ''' <summary>Number of MoE expert layers kept on the CPU (-ncmoe).</summary>
    <DataMember(Name:="cpuMoeLayers", EmitDefaultValue:=False)> Public Property CpuMoeLayers As Double?
    ''' <summary>Memory-map the model file (llama.cpp default: on). Off = pass --no-mmap.</summary>
    <DataMember(Name:="useMmap")> Public Property UseMmap As Boolean
    ''' <summary>Lock the model in RAM so Windows can't page it out (--mlock).</summary>
    <DataMember(Name:="useMlock")> Public Property UseMlock As Boolean
    ''' <summary>Automatically load a matching "mmproj" vision file found next to the model.</summary>
    <DataMember(Name:="loadVisionProjector")> Public Property LoadVisionProjector As Boolean
    ''' <summary>
    ''' File name of the vision file to use when there are several next to the model; "" = Automatic
    ''' (see ModelCatalog.ChooseVisionProjector). Ignored if that file isn't next to the selected model.
    ''' </summary>
    <DataMember(Name:="visionProjectorFile", EmitDefaultValue:=False)> Public Property VisionProjectorFile As String

#End Region

#Region "Sampling"

    <DataMember(Name:="temperature", EmitDefaultValue:=False)> Public Property Temperature As Double?
    <DataMember(Name:="topK", EmitDefaultValue:=False)> Public Property TopK As Double?
    <DataMember(Name:="topP", EmitDefaultValue:=False)> Public Property TopP As Double?
    <DataMember(Name:="minP", EmitDefaultValue:=False)> Public Property MinP As Double?
    <DataMember(Name:="typicalP", EmitDefaultValue:=False)> Public Property TypicalP As Double?
    <DataMember(Name:="topNSigma", EmitDefaultValue:=False)> Public Property TopNSigma As Double?
    <DataMember(Name:="xtcProbability", EmitDefaultValue:=False)> Public Property XtcProbability As Double?
    <DataMember(Name:="xtcThreshold", EmitDefaultValue:=False)> Public Property XtcThreshold As Double?
    ''' <summary>"", "0" (off), "1" (Mirostat), "2" (Mirostat 2.0).</summary>
    <DataMember(Name:="mirostat", EmitDefaultValue:=False)> Public Property Mirostat As String
    <DataMember(Name:="mirostatLearningRate", EmitDefaultValue:=False)> Public Property MirostatLearningRate As Double?
    <DataMember(Name:="mirostatEntropy", EmitDefaultValue:=False)> Public Property MirostatEntropy As Double?
    <DataMember(Name:="dynamicTemperatureRange", EmitDefaultValue:=False)> Public Property DynamicTemperatureRange As Double?
    <DataMember(Name:="dynamicTemperatureExponent", EmitDefaultValue:=False)> Public Property DynamicTemperatureExponent As Double?

#End Region

#Region "Repetition & penalties"

    <DataMember(Name:="repeatPenalty", EmitDefaultValue:=False)> Public Property RepeatPenalty As Double?
    <DataMember(Name:="repeatLastN", EmitDefaultValue:=False)> Public Property RepeatLastN As Double?
    <DataMember(Name:="presencePenalty", EmitDefaultValue:=False)> Public Property PresencePenalty As Double?
    <DataMember(Name:="frequencyPenalty", EmitDefaultValue:=False)> Public Property FrequencyPenalty As Double?
    <DataMember(Name:="dryMultiplier", EmitDefaultValue:=False)> Public Property DryMultiplier As Double?
    <DataMember(Name:="dryBase", EmitDefaultValue:=False)> Public Property DryBase As Double?
    <DataMember(Name:="dryAllowedLength", EmitDefaultValue:=False)> Public Property DryAllowedLength As Double?
    <DataMember(Name:="dryPenaltyLastN", EmitDefaultValue:=False)> Public Property DryPenaltyLastN As Double?

#End Region

#Region "Output & chat template"

    ''' <summary>Maximum tokens per reply (-n). -1 = unlimited.</summary>
    <DataMember(Name:="maxTokens", EmitDefaultValue:=False)> Public Property MaxTokens As Double?
    ''' <summary>Random seed (-s). -1 = random each time.</summary>
    <DataMember(Name:="seed", EmitDefaultValue:=False)> Public Property Seed As Double?
    ''' <summary>Keep generating past the model's end-of-text token (--ignore-eos).</summary>
    <DataMember(Name:="ignoreEos")> Public Property IgnoreEos As Boolean
    ''' <summary>Use the model's built-in Jinja chat template (llama.cpp default: on). Off = --no-jinja.</summary>
    <DataMember(Name:="useJinja")> Public Property UseJinja As Boolean
    ''' <summary>Built-in template name to force (e.g. "chatml"); "" = use the model's own.</summary>
    <DataMember(Name:="chatTemplate", EmitDefaultValue:=False)> Public Property ChatTemplate As String
    ''' <summary>Extra JSON for the template, e.g. {"enable_thinking":false}.</summary>
    <DataMember(Name:="chatTemplateKwargs", EmitDefaultValue:=False)> Public Property ChatTemplateKwargs As String
    ''' <summary>Thinking / reasoning: "", "auto", "on", "off".</summary>
    <DataMember(Name:="reasoning", EmitDefaultValue:=False)> Public Property Reasoning As String
    ''' <summary>Max tokens the model may spend thinking. -1 = unlimited, 0 = none.</summary>
    <DataMember(Name:="reasoningBudget", EmitDefaultValue:=False)> Public Property ReasoningBudget As Double?
    ''' <summary>When the context fills up, drop old tokens and keep going (--context-shift). Default off.</summary>
    <DataMember(Name:="contextShift")> Public Property ContextShift As Boolean

#End Region

#Region "Creation and defaults"

    Public Sub New()
        ResetToLlamaDefaults()
    End Sub

    ''' <summary>The JSON reader skips the constructor, so set defaults before it fills in saved values.</summary>
    <OnDeserializing>
    Private Sub OnDeserializing(context As StreamingContext)
        ResetToLlamaDefaults()
    End Sub

    ''' <summary>
    ''' Clears everything back to "use llama.cpp's defaults": numbers blank, choices "",
    ''' and switches at the same position llama.cpp uses when the option isn't given.
    ''' </summary>
    Public Sub ResetToLlamaDefaults()
        SystemPrompt = String.Empty

        ContextSize = Nothing : GpuLayersMode = String.Empty : GpuLayers = Nothing
        Threads = Nothing : ThreadsBatch = Nothing : BatchSize = Nothing : MicroBatchSize = Nothing
        FlashAttention = String.Empty : CacheTypeK = String.Empty : CacheTypeV = String.Empty
        SplitMode = String.Empty : TensorSplit = String.Empty : MainGpu = Nothing : CpuMoeLayers = Nothing
        UseMmap = True : UseMlock = False : LoadVisionProjector = True : VisionProjectorFile = String.Empty

        ClearPresetManagedValues()
        TypicalP = Nothing : TopNSigma = Nothing : XtcProbability = Nothing : XtcThreshold = Nothing
        Mirostat = String.Empty : MirostatLearningRate = Nothing : MirostatEntropy = Nothing
        DynamicTemperatureRange = Nothing : DynamicTemperatureExponent = Nothing

        RepeatLastN = Nothing : DryBase = Nothing : DryAllowedLength = Nothing : DryPenaltyLastN = Nothing

        Seed = Nothing : IgnoreEos = False : UseJinja = True : ChatTemplate = String.Empty
        ReasoningBudget = Nothing : ContextShift = False
    End Sub

    ''' <summary>
    ''' Clears just the values a model preset controls, so applying a preset never leaves
    ''' behind values from a previously applied one (e.g. another model's template options).
    ''' </summary>
    Private Sub ClearPresetManagedValues()
        Temperature = Nothing : TopK = Nothing : TopP = Nothing : MinP = Nothing
        RepeatPenalty = Nothing : PresencePenalty = Nothing : FrequencyPenalty = Nothing : DryMultiplier = Nothing
        ContextSize = Nothing : MaxTokens = Nothing
        ChatTemplateKwargs = String.Empty : Reasoning = String.Empty
    End Sub

#End Region

#Region "Presets"

    ''' <summary>
    ''' Applies a model preset: clears the preset-controlled values, then copies in every value the
    ''' preset specifies. Hardware settings (threads, GPU layers, etc.) are never touched.
    ''' </summary>
    Public Sub ApplyPreset(preset As PresetValues)
        If preset Is Nothing Then Return
        ClearPresetManagedValues()

        Temperature = preset.Temperature
        TopK = preset.TopK
        TopP = preset.TopP
        MinP = preset.MinP
        RepeatPenalty = preset.RepeatPenalty
        PresencePenalty = preset.PresencePenalty
        FrequencyPenalty = preset.FrequencyPenalty
        DryMultiplier = preset.DryMultiplier
        ContextSize = preset.ContextSize
        MaxTokens = preset.MaxTokens
        ChatTemplateKwargs = If(preset.ChatTemplateKwargs, String.Empty)
        Reasoning = If(preset.Reasoning, String.Empty)
    End Sub

#End Region

#Region "Copying and describing (used by model profiles)"

    ''' <summary>
    ''' Every saved setting: the properties marked &lt;DataMember&gt;. Looked up once. Copying and
    ''' comparing go through this list, so a setting added to this class later is included
    ''' in profiles without any other change.
    ''' </summary>
    Private Shared ReadOnly savedSettingProperties As PropertyInfo() =
        GetType(LaunchSettings).GetProperties(BindingFlags.Public Or BindingFlags.Instance).
            Where(Function(settingProperty) settingProperty.IsDefined(GetType(DataMemberAttribute), False)).
            ToArray()

    ''' <summary>Replaces every setting (system prompt and hardware included) with the values in "source".</summary>
    Public Sub CopyFrom(source As LaunchSettings)
        If source Is Nothing Then Return
        For Each settingProperty In savedSettingProperties
            settingProperty.SetValue(Me, settingProperty.GetValue(source))
        Next
    End Sub

    ''' <summary>A separate copy of these settings (so a saved profile doesn't change while the pages are edited).</summary>
    Public Function CreateCopy() As LaunchSettings
        Dim copy As New LaunchSettings()
        copy.CopyFrom(Me)
        Return copy
    End Function

    ''' <summary>How many settings differ from llama.cpp's defaults (a blank system prompt counts as default).</summary>
    Public Function CountChangedSettings() As Integer
        Dim defaults As New LaunchSettings()
        Return savedSettingProperties.Count(Function(settingProperty) Not AreSameSettingValue(settingProperty.GetValue(Me), settingProperty.GetValue(defaults)))
    End Function

    ''' <summary>
    ''' True when two setting values mean the same thing. Values are compared as text, so Nothing,
    ''' "" and a blank number box all count as "not set"; 0.7 and 0.7 or True and True match.
    ''' </summary>
    Private Shared Function AreSameSettingValue(first As Object, second As Object) As Boolean
        Dim firstText = Convert.ToString(first, CultureInfo.InvariantCulture)
        Dim secondText = Convert.ToString(second, CultureInfo.InvariantCulture)
        Return String.Equals(firstText, secondText, StringComparison.Ordinal)
    End Function

    ''' <summary>
    ''' A short summary of the most important values, for the "What will be set" box on the
    ''' Model Presets page, e.g. "System prompt (240 characters) · Temperature 0.7 · Context 32768 ·
    ''' Threads 8 · 14 settings changed from llama.cpp defaults".
    ''' </summary>
    Public Function Describe() As String
        Dim parts As New List(Of String)()
        If Not String.IsNullOrWhiteSpace(SystemPrompt) Then parts.Add("System prompt (" & SystemPrompt.Length.ToString(CultureInfo.InvariantCulture) & " characters)")
        AddDescriptionPart(parts, "Temperature", Temperature)
        AddDescriptionPart(parts, "Top-K", TopK)
        AddDescriptionPart(parts, "Top-P", TopP)
        AddDescriptionPart(parts, "Min-P", MinP)
        AddDescriptionPart(parts, "Repeat penalty", RepeatPenalty)
        AddDescriptionPart(parts, "Context", ContextSize)
        AddDescriptionPart(parts, "Max tokens", MaxTokens)
        AddDescriptionPart(parts, "Threads", Threads)
        If Not String.IsNullOrEmpty(GpuLayersMode) Then parts.Add("GPU layers " & If(GpuLayersMode = "custom" AndAlso GpuLayers.HasValue, GpuLayers.Value.ToString(DescriptionNumberFormat, CultureInfo.InvariantCulture), GpuLayersMode))
        If Not String.IsNullOrEmpty(Reasoning) Then parts.Add("Reasoning " & Reasoning)

        Dim changedCount = CountChangedSettings()
        If changedCount = 0 Then Return "Everything at llama.cpp defaults."
        parts.Add(changedCount.ToString(CultureInfo.InvariantCulture) & If(changedCount = 1, " setting", " settings") & " changed from llama.cpp defaults")
        Return String.Join(DescriptionSeparator, parts)
    End Function

    ''' <summary>Numbers in the summary: up to three decimals, no trailing zeros.</summary>
    Private Const DescriptionNumberFormat As String = "0.###"
    ''' <summary>Between the parts of the summary (same as the preset summaries).</summary>
    Private Const DescriptionSeparator As String = "  ·  "

    Private Shared Sub AddDescriptionPart(parts As List(Of String), label As String, value As Double?)
        If value.HasValue Then parts.Add(label & " " & value.Value.ToString(DescriptionNumberFormat, CultureInfo.InvariantCulture))
    End Sub

#End Region

End Class
