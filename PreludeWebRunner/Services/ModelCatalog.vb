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

    ''' <summary>Matches the split-model suffix, e.g. "-00001-of-00003.gguf" (group 1 = part number, group 2 = "-of-NNNNN.gguf").</summary>
    Private Shared ReadOnly SplitPartSuffix As New Regex("-(\d{5})(-of-\d{5}\.gguf)$", RegexOptions.IgnoreCase)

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

        Dim normalizedRoot = TrimTrailingSeparators(Path.GetFullPath(rootFolder))

        For Each folder In EnumerateFoldersSafely(rootFolder)
            Dim ggufFiles = GetFilesSafely(folder)
            If ggufFiles.Length = 0 Then Continue For

            Dim visionProjectors = ggufFiles.Where(Function(file) IsVisionProjector(file)).
                                             OrderBy(Function(file) Path.GetFileName(file), StringComparer.OrdinalIgnoreCase).
                                             ToList()

            Dim modelFiles = ggufFiles.Where(Function(file) Not IsVisionProjector(file) AndAlso Not IsLaterSplitPart(file)).ToList()
            If modelFiles.Count = 0 Then Continue For

            Dim isSubFolder = Not String.Equals(TrimTrailingSeparators(Path.GetFullPath(folder)), normalizedRoot, StringComparison.OrdinalIgnoreCase)
            Dim folderModels As New List(Of ModelEntry)(modelFiles.Count)

            For Each modelFile In modelFiles
                Dim baseName = GetBaseName(modelFile)
                Dim friendlyName = MakeFriendlyName(baseName)
                folderModels.Add(New ModelEntry With {
                    .FileBaseName = baseName,
                    .FriendlyName = friendlyName,
                    .DisplayName = friendlyName,
                    .FullPath = modelFile,
                    .SizeBytes = GetTotalModelSize(modelFile)
                })
            Next

            ' Match vision projectors to the specific model(s) they belong to, so a single mmproj file in
            ' a shared "models" folder isn't wrongly attached to unrelated text-only models next to it.
            AssignVisionProjectors(folderModels, visionProjectors, isSubFolder)
            models.AddRange(folderModels)
        Next

        Return models.OrderBy(Function(model) model.DisplayName, StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    ''' <summary>Readable size, e.g. "4.7 GB" or "640 MB" (or KB for small downloads).</summary>
    Public Shared Function FormatSize(sizeBytes As Long) As String
        Const BytesPerGigabyte As Double = 1024.0 * 1024.0 * 1024.0
        Const BytesPerMegabyte As Double = 1024.0 * 1024.0
        Const BytesPerKilobyte As Double = 1024.0
        If sizeBytes >= BytesPerGigabyte Then Return (sizeBytes / BytesPerGigabyte).ToString("0.0", Globalization.CultureInfo.InvariantCulture) & " GB"
        If sizeBytes >= BytesPerMegabyte Then Return (sizeBytes / BytesPerMegabyte).ToString("0", Globalization.CultureInfo.InvariantCulture) & " MB"
        Return Math.Max(0.0, sizeBytes / BytesPerKilobyte).ToString("0", Globalization.CultureInfo.InvariantCulture) & " KB"
    End Function

#Region "Vision projectors (mmproj)"

    ''' <summary>Characters that split a file name into words when matching vision files to models.</summary>
    Private Shared ReadOnly FileNameWordSeparators As Char() = {"-"c, "_"c, "."c, " "c}
    ''' <summary>Generic words that say nothing about which model family a vision file belongs to.</summary>
    Private Shared ReadOnly IgnoredMatchWords As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        VisionProjectorMarker, "gguf", "model", "ggml", "instruct", "chat", "it", "base", "hf", "ud", "vision", "projector"
    }

    ''' <summary>
    ''' The vision file to load for a model (full path), or "" if it has none:
    '''   1. the file the user chose on the Hardware page, if it belongs to this model;
    '''   2. otherwise the only matching vision file for this model;
    '''   3. otherwise (several) the one whose name shares the most identifying words with the model's name,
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
        Dim modelWords = GetIdentifyingWords(model.FileBaseName)
        Return model.VisionProjectorPaths.
            OrderByDescending(Function(projectorPath) ScoreProjectorMatch(modelWords, GetIdentifyingWords(Path.GetFileNameWithoutExtension(projectorPath)))).
            First()
    End Function

    ''' <summary>
    ''' Attaches each vision file in a folder only to the model(s) it matches:
    '''   * A generic projector (e.g. "mmproj-f16.gguf", with no model name in it) belongs to the models
    '''     in its dedicated sub-folder, or to the sole model when the folder only holds one model.
    '''   * A named projector (e.g. "mmproj-Gemma-3-12B-F16.gguf") only attaches to models that share its
    '''     family name (without conflicting size tags) and achieve the best match score in that folder.
    ''' </summary>
    Private Shared Sub AssignVisionProjectors(folderModels As List(Of ModelEntry),
                                              visionProjectors As List(Of String),
                                              isSubFolder As Boolean)
        If visionProjectors.Count = 0 OrElse folderModels.Count = 0 Then Return

        Dim modelWordSets = folderModels.Select(Function(model) GetIdentifyingWords(model.FileBaseName)).ToList()

        For Each projectorPath In visionProjectors
            Dim projectorWords = GetIdentifyingWords(Path.GetFileNameWithoutExtension(projectorPath))

            If projectorWords.Count = 0 Then
                If isSubFolder OrElse folderModels.Count = 1 Then
                    For Each model In folderModels
                        model.VisionProjectorPaths.Add(projectorPath)
                    Next
                End If
                Continue For
            End If

            Dim scores = modelWordSets.Select(Function(words) ScoreProjectorMatch(words, projectorWords)).ToArray()
            Dim bestScore = scores.Max()
            If bestScore <= 0 Then Continue For

            For index = 0 To folderModels.Count - 1
                If scores(index) = bestScore Then
                    folderModels(index).VisionProjectorPaths.Add(projectorPath)
                End If
            Next
        Next
    End Sub

    ''' <summary>
    ''' How strongly a model's identifying words match a projector's (0 = incompatible / unrelated).
    ''' Requires at least one shared family word (not just a version digit or parameter size), and rejects
    ''' conflicting parameter sizes (so a 12B projector never attaches to a 4B model).
    ''' </summary>
    Private Shared Function ScoreProjectorMatch(modelWords As HashSet(Of String), projectorWords As HashSet(Of String)) As Integer
        If modelWords.Count = 0 OrElse projectorWords.Count = 0 Then Return 0

        Dim sharedWords = projectorWords.Where(Function(word) modelWords.Contains(word)).ToList()
        Dim hasSharedFamilyWord = sharedWords.Any(Function(word) IsFamilyIdentifierWord(word))
        If Not hasSharedFamilyWord Then Return 0

        Dim projectorSizes = projectorWords.Where(Function(word) SizeWord.IsMatch(word)).ToList()
        Dim modelSizes = modelWords.Where(Function(word) SizeWord.IsMatch(word)).ToList()
        If projectorSizes.Count > 0 AndAlso modelSizes.Count > 0 AndAlso
           Not projectorSizes.Any(Function(size) modelSizes.Contains(size)) Then
            Return 0
        End If

        Return sharedWords.Count
    End Function

    ''' <summary>True for a model-family word (contains a letter and isn't just a parameter count such as "8b").</summary>
    Private Shared Function IsFamilyIdentifierWord(word As String) As Boolean
        Return word.Length >= 2 AndAlso
               word.Any(Function(character) Char.IsLetter(character)) AndAlso
               Not SizeWord.IsMatch(word)
    End Function

    ''' <summary>
    ''' Model-identifying words from a file name in lower case, stripping quantisation tags (Q4_K_M, F16...)
    ''' and generic markers (mmproj, instruct, it...) first so "F16" alone never links two unrelated models.
    ''' </summary>
    Private Shared Function GetIdentifyingWords(fileName As String) As HashSet(Of String)
        Dim result As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If String.IsNullOrWhiteSpace(fileName) Then Return result

        ' Strip quantisation segments (such as "Q4_K_M" or "IQ4_XS") before splitting on underscores.
        Dim hyphenParts = fileName.ToLowerInvariant().Split({"-"c, " "c}, StringSplitOptions.RemoveEmptyEntries)
        For Each part In hyphenParts
            If QuantisationWord.IsMatch(part) OrElse IgnoredMatchWords.Contains(part) Then Continue For
            For Each subWord In part.Split({"_"c, "."c}, StringSplitOptions.RemoveEmptyEntries)
                If QuantisationWord.IsMatch(subWord) OrElse IgnoredMatchWords.Contains(subWord) Then Continue For
                result.Add(subWord)
            Next
        Next
        Return result
    End Function

#End Region

#Region "Helpers"

    Private Const MaxFolderScanDepth As Integer = 32

    Private Shared Function IsVisionProjector(filePath As String) As Boolean
        Return Path.GetFileName(filePath).IndexOf(VisionProjectorMarker, StringComparison.OrdinalIgnoreCase) >= 0
    End Function

    ''' <summary>
    ''' Size of the whole model in bytes. For a split model ("...-00001-of-00003.gguf") the parts from
    ''' the same split set are added together, so sizes, sorting and the loading percentage reflect the full model.
    ''' </summary>
    Private Shared Function GetTotalModelSize(firstPartPath As String) As Long
        Dim fileName = Path.GetFileName(firstPartPath)
        Dim match = SplitPartSuffix.Match(fileName)
        If Not match.Success Then Return GetFileSizeSafely(firstPartPath)

        ' Every part shares the name before "-NNNNN-of-NNNNN.gguf" AND the "-of-NNNNN.gguf" total count.
        Dim sharedPrefix = fileName.Substring(0, match.Index)
        Dim totalPartsSuffix = match.Groups(2).Value
        Dim folder = Path.GetDirectoryName(firstPartPath)
        Return GetFilesSafely(folder).
            Where(Function(partPath)
                      Dim partName = Path.GetFileName(partPath)
                      Return partName.Length = fileName.Length AndAlso
                             partName.StartsWith(sharedPrefix, StringComparison.OrdinalIgnoreCase) AndAlso
                             partName.EndsWith(totalPartsSuffix, StringComparison.OrdinalIgnoreCase) AndAlso
                             SplitPartSuffix.IsMatch(partName)
                  End Function).
            Sum(Function(partPath) GetFileSizeSafely(partPath))
    End Function

    Private Shared Function GetFileSizeSafely(filePath As String) As Long
        Try
            Return New FileInfo(filePath).Length
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return 0L
        End Try
    End Function

    ''' <summary>True for part 2 onwards of a split model.</summary>
    Private Shared Function IsLaterSplitPart(filePath As String) As Boolean
        Dim match = SplitPartSuffix.Match(Path.GetFileName(filePath))
        Return match.Success AndAlso Integer.Parse(match.Groups(1).Value, Globalization.CultureInfo.InvariantCulture) <> FirstSplitPartNumber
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

    ''' <summary>
    ''' The root folder and every sub-folder below it, skipping any that can't be opened and guarding
    ''' against circular NTFS junctions / symbolic links so scanning can never loop forever.
    ''' </summary>
    Private Shared Function EnumerateFoldersSafely(rootFolder As String) As List(Of String)
        Dim found As New List(Of String)()
        Dim visitedTargets As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim pending As New Stack(Of KeyValuePair(Of String, Integer))()
        pending.Push(New KeyValuePair(Of String, Integer)(rootFolder, 0))

        While pending.Count > 0
            Dim entry = pending.Pop()
            Dim current = entry.Key
            Dim depth = entry.Value

            Dim resolvedTarget = TryResolveFolderTarget(current)
            If resolvedTarget Is Nothing Then
                ' If the target couldn't be resolved and this child is a symlink/junction, skip it to stay safe.
                If depth > 0 AndAlso IsReparsePointSafely(current) Then Continue While
                resolvedTarget = TrimTrailingSeparators(Path.GetFullPath(current))
            End If

            If Not visitedTargets.Add(resolvedTarget) Then Continue While
            found.Add(current)

            If depth >= MaxFolderScanDepth Then Continue While

            Try
                For Each subFolder In Directory.GetDirectories(current)
                    pending.Push(New KeyValuePair(Of String, Integer)(subFolder, depth + 1))
                Next
            Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
                ' No access to this folder - just skip it.
            End Try
        End While

        Return found
    End Function

    ''' <summary>Resolves a directory (following junctions / symlinks) to its true target path, or Nothing if unavailable.</summary>
    Private Shared Function TryResolveFolderTarget(folder As String) As String
        Dim handle = NativeMethods.CreateFile(folder, 0, NativeMethods.FILE_SHARE_ALL, IntPtr.Zero,
                                              NativeMethods.OPEN_EXISTING, NativeMethods.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero)
        If handle = IntPtr.Zero OrElse handle = NativeMethods.INVALID_HANDLE_VALUE Then Return Nothing
        Try
            Dim buffer As New Text.StringBuilder(512)
            Dim length = NativeMethods.GetFinalPathNameByHandle(handle, buffer, buffer.Capacity, 0)
            If length >= buffer.Capacity Then
                buffer.Capacity = length + 1
                length = NativeMethods.GetFinalPathNameByHandle(handle, buffer, buffer.Capacity, 0)
            End If
            If length <= 0 Then Return Nothing
            Return TrimTrailingSeparators(buffer.ToString(0, length))
        Finally
            NativeMethods.CloseHandle(handle)
        End Try
    End Function

    Private Shared Function IsReparsePointSafely(folder As String) As Boolean
        Try
            Return (File.GetAttributes(folder) And FileAttributes.ReparsePoint) <> 0
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return True
        End Try
    End Function

    Private Shared Function TrimTrailingSeparators(folderPath As String) As String
        Return folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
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
