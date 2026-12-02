' =====================================================================
'  ModelCatalog.vb
'  ---------------------------------------------------------------------
'  Finds model files (.gguf) in the models folder and its sub-folders
'  (so LM Studio-style "publisher\model\file.gguf" layouts work too).
'
'  Skipped:
'    * vision projector files ("mmproj...gguf") - they're not models on
'      their own; instead every one in a folder is listed on the models in
'      that folder, and ChooseVisionProjector picks which one to load
'    * parts 2, 3, ... of split models ("-00002-of-00003.gguf"); llama.cpp
'      loads the other parts automatically when given part 1
' =====================================================================

Imports System.IO
Imports System.Text.RegularExpressions

Public NotInheritable Class ModelCatalog

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    Private Const ModelFileSearchPattern As String = "*.gguf"
    Private Const VisionProjectorMarker As String = "mmproj"
    Private Const FirstSplitPartNumber As Integer = 1

    ''' <summary>Matches the split-model suffix, e.g. "-00001-of-00003.gguf" (group 1 = part number).</summary>
    Private Shared ReadOnly SplitPartSuffix As New Regex("-(\d{5})-of-\d{5}\.gguf$", RegexOptions.IgnoreCase)

#Region "Friendly display names"

    ' File names are split on hyphens into words, and each word is tidied by these rules
    ' (first matching rule wins). The real file name is never changed - this is display only.
    '   e.g. "deepseek-coder-lite-v2-q4_k_m.gguf" -> "Deepseek Coder Lite v2 Q4_K_M"

    ''' <summary>Character that separates words in model file names.</summary>
    Private Const FileNameWordSeparator As Char = "-"c

    ''' <summary>Quantisation tags - shown in capitals: q4_k_m -> Q4_K_M, iq4_xs -> IQ4_XS, bf16 -> BF16.</summary>
    Private Shared ReadOnly QuantisationWord As New Regex("^(i?q\d[a-z0-9_]*|f16|f32|bf16|fp16|fp32|fp8|mxfp4)$", RegexOptions.IgnoreCase)

    ''' <summary>Model sizes - shown in capitals: 8b -> 8B, 0.6b -> 0.6B, a3b -> A3B, e4b -> E4B, 8x7b -> 8X7B.</summary>
    Private Shared ReadOnly SizeWord As New Regex("^([ae]?\d+(\.\d+)?[bkm]|\d+x\d+(\.\d+)?b)$", RegexOptions.IgnoreCase)

    ''' <summary>Version numbers - left lower case: v2, v0.3.</summary>
    Private Shared ReadOnly VersionWord As New Regex("^v\d[\d.]*$")

    ''' <summary>
    ''' Common abbreviations that look wrong with just a capital first letter (add more here as needed).
    ''' "it" = instruction-tuned (Gemma), "moe" = mixture of experts, "ud" = Unsloth Dynamic quants.
    ''' </summary>
    Private Shared ReadOnly KnownAbbreviations As New Dictionary(Of String, String)(StringComparer.Ordinal) From {
        {"it", "IT"},
        {"glm", "GLM"},
        {"gpt", "GPT"},
        {"oss", "OSS"},
        {"moe", "MoE"},
        {"ud", "UD"},
        {"lfm", "LFM"}
    }

    ''' <summary>
    ''' Turns a model file name (without ".gguf") into a cleaner name for the dropdown:
    ''' hyphens become spaces, and each word is tidied by the rules above. Words that already
    ''' contain capitals (e.g. "DeepSeek", "Qwen3.5") are left exactly as the author wrote them.
    ''' </summary>
    Public Shared Function MakeFriendlyName(fileNameWithoutExtension As String) As String
        Dim words = fileNameWithoutExtension.Split({FileNameWordSeparator}, StringSplitOptions.RemoveEmptyEntries)
        Dim tidiedWords = words.Select(Function(word) TidyWord(word))
        Dim friendlyName = String.Join(" ", tidiedWords)
        ' Never show an empty name (e.g. a file called "-.gguf").
        Return If(friendlyName.Length > 0, friendlyName, fileNameWithoutExtension)
    End Function

    ''' <summary>Applies the first matching rule to one word.</summary>
    Private Shared Function TidyWord(word As String) As String
        If QuantisationWord.IsMatch(word) OrElse SizeWord.IsMatch(word) Then Return word.ToUpperInvariant()
        If VersionWord.IsMatch(word) Then Return word

        Dim isAllLowerCase = String.Equals(word, word.ToLowerInvariant(), StringComparison.Ordinal)
        If Not isAllLowerCase Then Return word

        Dim abbreviation As String = Nothing
        If KnownAbbreviations.TryGetValue(word, abbreviation) Then Return abbreviation

        ' Ordinary word: capital first letter.
        Return Char.ToUpperInvariant(word(0)) & word.Substring(1)
    End Function

#End Region

    ''' <summary>
    ''' Returns every loadable model under the folder, sorted by name. Folders that can't be read
    ''' (permissions etc.) are skipped rather than stopping the whole scan.
    ''' </summary>
    Public Shared Function FindModels(rootFolder As String) As List(Of ModelEntry)
        Dim models As New List(Of ModelEntry)()
        If String.IsNullOrWhiteSpace(rootFolder) OrElse Not Directory.Exists(rootFolder) Then Return models

        For Each folder In EnumerateFoldersSafely(rootFolder)
            Dim ggufFiles = GetFilesSafely(folder)
            If ggufFiles.Length = 0 Then Continue For

            ' Vision projectors in this folder (if any) belong to the models next to them.
            Dim visionProjectors = ggufFiles.Where(Function(file) IsVisionProjector(file)).
                                             OrderBy(Function(file) Path.GetFileName(file), StringComparer.OrdinalIgnoreCase).
                                             ToList()

            For Each modelFile In ggufFiles
                If IsVisionProjector(modelFile) Then Continue For
                If IsLaterSplitPart(modelFile) Then Continue For

                Dim baseName = GetBaseName(modelFile)
                Dim friendlyName = MakeFriendlyName(baseName)
                models.Add(New ModelEntry With {
                    .FileBaseName = baseName,
                    .FriendlyName = friendlyName,
                    .DisplayName = friendlyName,
                    .FullPath = modelFile,
                    .SizeBytes = GetTotalModelSize(modelFile),
                    .VisionProjectorPaths = visionProjectors
                })
            Next
        Next

        Return models.OrderBy(Function(model) model.DisplayName, StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    ''' <summary>Readable size, e.g. "4.7 GB".</summary>
    Public Shared Function FormatSize(sizeBytes As Long) As String
        Const BytesPerGigabyte As Double = 1024.0 * 1024.0 * 1024.0
        Const BytesPerMegabyte As Double = 1024.0 * 1024.0
        If sizeBytes >= BytesPerGigabyte Then Return (sizeBytes / BytesPerGigabyte).ToString("0.0") & " GB"
        Return (sizeBytes / BytesPerMegabyte).ToString("0") & " MB"
    End Function

#Region "Vision projectors (mmproj)"

    ''' <summary>Characters that split a file name into words when matching vision files to models.</summary>
    Private Shared ReadOnly FileNameWordSeparators As Char() = {"-"c, "_"c, "."c, " "c}
    ''' <summary>Words every vision file has, so they say nothing about which model it belongs to.</summary>
    Private Shared ReadOnly IgnoredMatchWords As String() = {VisionProjectorMarker, "gguf"}

    ''' <summary>
    ''' The vision file to load for a model (full path), or "" if it has none:
    '''   1. the file the user chose on the Hardware page, if it is next to this model;
    '''   2. otherwise the only vision file in the folder;
    '''   3. otherwise (several) the one whose name shares the most words with the model's name,
    '''      e.g. "mmproj-Qwen3.5-9B-F16" for "Qwen3.5-9B-Instruct-Q4_K_M". Ties go to the first by name.
    ''' </summary>
    Public Shared Function ChooseVisionProjector(model As ModelEntry, chosenFileName As String) As String
        If model Is Nothing OrElse Not model.HasVisionProjector Then Return String.Empty

        If Not String.IsNullOrEmpty(chosenFileName) Then
            Dim chosenPath = model.VisionProjectorPaths.FirstOrDefault(Function(projectorPath) String.Equals(Path.GetFileName(projectorPath), chosenFileName, StringComparison.OrdinalIgnoreCase))
            If chosenPath IsNot Nothing Then Return chosenPath
        End If

        If model.VisionProjectorPaths.Count = 1 Then Return model.VisionProjectorPaths(0)

        ' OrderByDescending keeps the original (alphabetical) order for equal scores.
        Dim modelWords = GetNameWords(model.FileBaseName)
        Return model.VisionProjectorPaths.
            OrderByDescending(Function(projectorPath) CountSharedWords(GetNameWords(Path.GetFileNameWithoutExtension(projectorPath)), modelWords)).
            First()
    End Function

    ''' <summary>How many words two names have in common.</summary>
    Private Shared Function CountSharedWords(firstWords As HashSet(Of String), secondWords As HashSet(Of String)) As Integer
        Return firstWords.Where(Function(word) secondWords.Contains(word)).Count()
    End Function

    ''' <summary>The words of a file name in lower case, e.g. "mmproj-Qwen3.5-9B-F16" -> qwen3, 5, 9b, f16.</summary>
    Private Shared Function GetNameWords(fileName As String) As HashSet(Of String)
        Dim words = If(fileName, String.Empty).ToLowerInvariant().Split(FileNameWordSeparators, StringSplitOptions.RemoveEmptyEntries)
        Return New HashSet(Of String)(words.Where(Function(word) Not IgnoredMatchWords.Contains(word)))
    End Function

#End Region

#Region "Helpers"

    Private Shared Function IsVisionProjector(filePath As String) As Boolean
        Return Path.GetFileName(filePath).IndexOf(VisionProjectorMarker, StringComparison.OrdinalIgnoreCase) >= 0
    End Function

    ''' <summary>True for part 2 onwards of a split model.</summary>
    ''' <summary>
    ''' Size of the whole model in bytes. For a split model ("...-00001-of-00003.gguf") the parts are
    ''' added together, so sizes, sorting and the loading percentage reflect the full model.
    ''' </summary>
    Private Shared Function GetTotalModelSize(firstPartPath As String) As Long
        Dim fileName = Path.GetFileName(firstPartPath)
        Dim match = SplitPartSuffix.Match(fileName)
        If Not match.Success Then Return New FileInfo(firstPartPath).Length

        ' Every part shares the name before the "-NNNNN-of-NNNNN.gguf" suffix.
        Dim sharedPrefix = fileName.Substring(0, match.Index)
        Dim folder = Path.GetDirectoryName(firstPartPath)
        Return GetFilesSafely(folder).
            Where(Function(partPath) Path.GetFileName(partPath).StartsWith(sharedPrefix, StringComparison.OrdinalIgnoreCase) AndAlso
                                     SplitPartSuffix.IsMatch(Path.GetFileName(partPath)) AndAlso
                                     Path.GetFileName(partPath).Length = fileName.Length).
            Sum(Function(partPath) New FileInfo(partPath).Length)
    End Function

    Private Shared Function IsLaterSplitPart(filePath As String) As Boolean
        Dim match = SplitPartSuffix.Match(Path.GetFileName(filePath))
        Return match.Success AndAlso Integer.Parse(match.Groups(1).Value) <> FirstSplitPartNumber
    End Function

    ''' <summary>
    ''' File name without ".gguf" (and without "-00001-of-0000N" for split models). The dropdown shows
    ''' this or its MakeFriendlyName version; the tooltip still shows the real file path.
    ''' </summary>
    Private Shared Function GetBaseName(filePath As String) As String
        Dim fileName = Path.GetFileName(filePath)
        Dim withoutSplitSuffix = SplitPartSuffix.Replace(fileName, ".gguf")
        Return Path.GetFileNameWithoutExtension(withoutSplitSuffix)
    End Function

    ''' <summary>The root folder and every sub-folder below it, skipping any that can't be opened.</summary>
    Private Shared Function EnumerateFoldersSafely(rootFolder As String) As List(Of String)
        Dim found As New List(Of String)()
        Dim pending As New Stack(Of String)()
        pending.Push(rootFolder)

        While pending.Count > 0
            Dim current = pending.Pop()
            found.Add(current)
            Try
                For Each subFolder In Directory.GetDirectories(current)
                    pending.Push(subFolder)
                Next
            Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
                ' No access to this folder - just skip it.
            End Try
        End While

        Return found
    End Function

    ''' <summary>The .gguf files directly inside one folder (empty if it can't be read).</summary>
    Private Shared Function GetFilesSafely(folder As String) As String()
        Try
            Return Directory.GetFiles(folder, ModelFileSearchPattern)
        Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
            Return New String() {}
        End Try
    End Function

#End Region

End Class
