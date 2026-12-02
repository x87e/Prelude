' =====================================================================
'  ModelDefaults.vb
'  ---------------------------------------------------------------------
'  Classes matching "model-defaults.json": a list of model families,
'  each with a "chat" and a "coding" set of recommended values.
'
'  Prelude's own model-defaults.json is built into the .exe (see
'  BuiltInFiles), so the presets are always there. Anyone can add to or
'  change them without a rebuild by putting their own model-defaults.json
'  (same layout) next to PreludeWebRunner.exe:
'    * a family with the same "name" as a built-in one replaces it;
'    * a family with a new name is added (listed before the built-in ones).
'  Prelude never creates that file itself. Any value left out of a preset
'  means "use llama.cpp's default".
' =====================================================================

Imports System.Globalization
Imports System.IO
Imports System.Runtime.Serialization

''' <summary>Root of model-defaults.json.</summary>
<DataContract>
Public Class ModelDefaultsFile

    <DataMember(Name:="families")>
    Public Property Families As List(Of ModelFamilyPreset)

    ''' <summary>
    ''' The model families to offer: Prelude's built-in ones, with any from a model-defaults.json next to
    ''' the .exe merged in (see MergeUserFamilies). Never throws: if something can't be read, the families
    ''' that could be read are still returned and errorMessage says what went wrong (empty when all is well).
    ''' </summary>
    Public Shared Function LoadFamilies(ByRef errorMessage As String) As List(Of ModelFamilyPreset)
        errorMessage = String.Empty
        Dim problems As New List(Of String)()

        ' 1. The built-in presets (compiled into Prelude, so they are always there).
        Dim families As New List(Of ModelFamilyPreset)()
        Try
            Dim builtIn = JsonFile.Parse(Of ModelDefaultsFile)(BuiltInFiles.ReadText(BuiltInFiles.ModelDefaultsFile))
            families.AddRange(UsableFamilies(builtIn))
        Catch ex As Exception When IsReadProblem(ex)
            ' Only possible if the built-in file was broken at build time.
            problems.Add("The built-in model presets couldn't be read: " & ex.Message)
        End Try

        ' 2. The user's own file, if they made one (optional - Prelude never creates it).
        If File.Exists(AppPaths.ModelDefaultsFile) Then
            Try
                Dim userFile = JsonFile.Load(Of ModelDefaultsFile)(AppPaths.ModelDefaultsFile)
                families = MergeUserFamilies(families, UsableFamilies(userFile))
            Catch ex As Exception When IsReadProblem(ex)
                problems.Add("Your model-defaults.json couldn't be read, so only the built-in presets are shown: " & ex.Message)
            End Try
        End If

        errorMessage = String.Join(" ", problems)
        Return families
    End Function

    ''' <summary>
    ''' Combines the built-in families with the user's: a user family with the same name as a built-in
    ''' one (any letter case) takes its place in the list; families with new names go first, so that when
    ''' a model file matches both a new family and a built-in one, the user's is picked.
    ''' </summary>
    Private Shared Function MergeUserFamilies(builtInFamilies As List(Of ModelFamilyPreset), userFamilies As List(Of ModelFamilyPreset)) As List(Of ModelFamilyPreset)
        Dim isSameName = Function(first As ModelFamilyPreset, second As ModelFamilyPreset) String.Equals(first.Name.Trim(), second.Name.Trim(), StringComparison.OrdinalIgnoreCase)

        ' Built-in families in their usual order, each swapped for the user's version if there is one.
        Dim replacedBuiltIns = builtInFamilies.Select(Function(builtIn) If(userFamilies.FirstOrDefault(Function(userFamily) isSameName(userFamily, builtIn)), builtIn)).ToList()

        ' The user's families that aren't replacing a built-in one.
        Dim newUserFamilies = userFamilies.Where(Function(userFamily) Not builtInFamilies.Any(Function(builtIn) isSameName(userFamily, builtIn))).ToList()

        Dim merged As New List(Of ModelFamilyPreset)(newUserFamilies)
        merged.AddRange(replacedBuiltIns)
        Return merged
    End Function

    ''' <summary>The families in a file that have a name (an entry without one can't be shown in the dropdown).</summary>
    Private Shared Function UsableFamilies(defaultsFile As ModelDefaultsFile) As List(Of ModelFamilyPreset)
        If defaultsFile Is Nothing OrElse defaultsFile.Families Is Nothing Then Return New List(Of ModelFamilyPreset)()
        Return defaultsFile.Families.Where(Function(family) family IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(family.Name)).ToList()
    End Function

    ''' <summary>
    ''' The errors reading or understanding a presets file can produce: missing / locked, no permission,
    ''' or not valid JSON (.NET's JSON reader reports bad JSON as a SerializationException or XmlException).
    ''' </summary>
    Private Shared Function IsReadProblem(ex As Exception) As Boolean
        Return TypeOf ex Is IOException OrElse
               TypeOf ex Is UnauthorizedAccessException OrElse
               TypeOf ex Is SerializationException OrElse
               TypeOf ex Is ArgumentException OrElse
               TypeOf ex Is InvalidCastException OrElse
               TypeOf ex Is System.Xml.XmlException
    End Function

End Class

''' <summary>One model family (e.g. "Qwen 3.5") with its Chat and Coding presets.</summary>
<DataContract>
Public Class ModelFamilyPreset

    ''' <summary>Name shown in the preset dropdown.</summary>
    <DataMember(Name:="name")> Public Property Name As String

    ''' <summary>Pieces of a model file name that identify this family (case-insensitive),
    ''' used to pre-select the family when a model is chosen. First matching family wins.</summary>
    <DataMember(Name:="matchFilenames")> Public Property MatchFilenames As List(Of String)

    ''' <summary>Short explanation shown under the dropdown.</summary>
    <DataMember(Name:="notes")> Public Property Notes As String

    ''' <summary>Where the recommended values came from.</summary>
    <DataMember(Name:="source")> Public Property Source As String

    <DataMember(Name:="chat")> Public Property Chat As PresetValues
    <DataMember(Name:="coding")> Public Property Coding As PresetValues

    ''' <summary>The dropdown shows whatever ToString returns.</summary>
    Public Overrides Function ToString() As String
        Return Name
    End Function

    ''' <summary>True if any of this family's name fragments appears in the given model file name.</summary>
    Public Function MatchesModelFile(modelFileName As String) As Boolean
        If MatchFilenames Is Nothing OrElse String.IsNullOrEmpty(modelFileName) Then Return False
        Dim lowerFileName = modelFileName.ToLowerInvariant()
        Return MatchFilenames.Any(Function(fragment) Not String.IsNullOrEmpty(fragment) AndAlso
                                                     lowerFileName.Contains(fragment.ToLowerInvariant()))
    End Function

End Class

''' <summary>One preset (Chat or Coding). Every value is optional.</summary>
<DataContract>
Public Class PresetValues

    <DataMember(Name:="temperature", EmitDefaultValue:=False)> Public Property Temperature As Double?
    <DataMember(Name:="topK", EmitDefaultValue:=False)> Public Property TopK As Double?
    <DataMember(Name:="topP", EmitDefaultValue:=False)> Public Property TopP As Double?
    <DataMember(Name:="minP", EmitDefaultValue:=False)> Public Property MinP As Double?
    <DataMember(Name:="repeatPenalty", EmitDefaultValue:=False)> Public Property RepeatPenalty As Double?
    <DataMember(Name:="presencePenalty", EmitDefaultValue:=False)> Public Property PresencePenalty As Double?
    <DataMember(Name:="frequencyPenalty", EmitDefaultValue:=False)> Public Property FrequencyPenalty As Double?
    <DataMember(Name:="dryMultiplier", EmitDefaultValue:=False)> Public Property DryMultiplier As Double?
    <DataMember(Name:="contextSize", EmitDefaultValue:=False)> Public Property ContextSize As Double?
    <DataMember(Name:="maxTokens", EmitDefaultValue:=False)> Public Property MaxTokens As Double?
    <DataMember(Name:="chatTemplateKwargs", EmitDefaultValue:=False)> Public Property ChatTemplateKwargs As String
    <DataMember(Name:="reasoning", EmitDefaultValue:=False)> Public Property Reasoning As String

    ''' <summary>One-line summary of what applying this preset will set, for the preview text.</summary>
    Public Function Describe() As String
        Dim parts As New List(Of String)()
        AddPart(parts, "Temperature", Temperature)
        AddPart(parts, "Top-K", TopK)
        AddPart(parts, "Top-P", TopP)
        AddPart(parts, "Min-P", MinP)
        AddPart(parts, "Repeat penalty", RepeatPenalty)
        AddPart(parts, "Presence penalty", PresencePenalty)
        AddPart(parts, "Frequency penalty", FrequencyPenalty)
        AddPart(parts, "DRY", DryMultiplier)
        AddPart(parts, "Context", ContextSize)
        AddPart(parts, "Max tokens", MaxTokens)
        If Not String.IsNullOrEmpty(Reasoning) Then parts.Add("Reasoning " & Reasoning)
        If Not String.IsNullOrEmpty(ChatTemplateKwargs) Then parts.Add("Template options " & ChatTemplateKwargs)
        Return If(parts.Count = 0, "No values set (llama.cpp defaults).", String.Join("  ·  ", parts))
    End Function

    Private Shared Sub AddPart(parts As List(Of String), label As String, value As Double?)
        If value.HasValue Then parts.Add(label & " " & value.Value.ToString("0.###", CultureInfo.InvariantCulture))
    End Sub

End Class
