' =====================================================================
'  ModelProfile.vb
'  ---------------------------------------------------------------------
'  A model profile: the user's own saved copy of every Advanced Setting
'  (system prompt, hardware, sampling, template... everything in
'  LaunchSettings), under a name they choose, e.g. "My coding setup".
'
'  Application settings (theme, logo, tray and so on) are NOT part of a
'  profile - they belong to Prelude, not to a model.
'
'  All saved profiles live together in model-profiles.json next to the
'  .exe (see ModelProfileStore), created when the first one is saved.
'  Export writes a single profile on its own, in this form, so it can be
'  shared, backed up or imported on another PC:
'
'      {
'        "kind": "prelude-model-profile",
'        "formatVersion": 1,
'        "name": "My coding setup",
'        "autoUseForModelFile": "Qwen3.5-9B-Instruct-Q4_K_M.gguf",
'        "savedAt": "2026-11-25 14:30",
'        "settings": { "systemPrompt": "...", "temperature": 0.6, ... }
'      }
'
'  Also here: PresetChoice, one entry of the "Model family or profile"
'  dropdown on the Model Presets page (Custom, a profile, or a family).
' =====================================================================

Imports System.IO
Imports System.Runtime.Serialization

<DataContract>
Public Class ModelProfile

    ''' <summary>Written into every profile file, so Import can tell a profile from any other .json file.</summary>
    Public Const FileKind As String = "prelude-model-profile"

    ''' <summary>Format of the file. Raise this if the layout ever changes in a way older versions can't read.</summary>
    Public Const CurrentFormatVersion As Integer = 1

    ''' <summary>How "savedAt" is written (local time, readable in the file).</summary>
    Public Const SavedAtFormat As String = "yyyy-MM-dd HH:mm"

    ''' <summary>Longest profile name allowed (keeps the dropdown and file names sensible).</summary>
    Public Const MaximumNameLength As Integer = 60

    ''' <summary>Always FileKind; checked on import.</summary>
    <DataMember(Name:="kind", Order:=0)>
    Public Property Kind As String = FileKind

    ''' <summary>Always CurrentFormatVersion when saved by this version.</summary>
    <DataMember(Name:="formatVersion", Order:=1)>
    Public Property FormatVersion As Integer = CurrentFormatVersion

    ''' <summary>The name the user gave it (shown in the dropdown).</summary>
    <DataMember(Name:="name", Order:=2)>
    Public Property Name As String

    ''' <summary>
    ''' Model file name (e.g. "Qwen3.5-9B-Instruct-Q4_K_M.gguf") this profile loads for automatically
    ''' when that model is picked in the main dropdown. Empty = only loaded by hand.
    ''' Only the file name is kept (not the folder), so it still matches after models are moved.
    ''' </summary>
    <DataMember(Name:="autoUseForModelFile", Order:=3, EmitDefaultValue:=False)>
    Public Property AutoUseForModelFile As String

    ''' <summary>When it was last saved (SavedAtFormat, local time). Information only.</summary>
    <DataMember(Name:="savedAt", Order:=4, EmitDefaultValue:=False)>
    Public Property SavedAt As String

    ''' <summary>Every Advanced Setting, exactly as they were when the profile was saved.</summary>
    <DataMember(Name:="settings", Order:=5)>
    Public Property Settings As LaunchSettings

    ''' <summary>Backing value for StoreId (Nothing until first asked for).</summary>
    Private storeIdValue As String

    ''' <summary>
    ''' Tells profiles apart inside ModelProfileStore while Prelude runs (two profiles never share one),
    ''' so saving an existing profile replaces it rather than adding a copy. Not saved in any file:
    ''' every profile read from disk simply gets a new one. Made on first use, because reading a
    ''' profile from JSON skips the normal constructor and property initialisers.
    ''' </summary>
    Public Property StoreId As String
        Get
            If storeIdValue Is Nothing Then storeIdValue = Guid.NewGuid().ToString()
            Return storeIdValue
        End Get
        Set(value As String)
            storeIdValue = value
        End Set
    End Property

    ''' <summary>True if this profile should load by itself for the given model file name.</summary>
    Public Function IsAutoUsedFor(modelFileName As String) As Boolean
        Return Not String.IsNullOrEmpty(AutoUseForModelFile) AndAlso
               String.Equals(AutoUseForModelFile, modelFileName, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>True when the file has the right "kind", a supported format version and settings (used to check imports).</summary>
    Public Function IsValidProfile() As Boolean
        Return String.Equals(Kind, FileKind, StringComparison.Ordinal) AndAlso
               FormatVersion <= CurrentFormatVersion AndAlso
               Settings IsNot Nothing AndAlso
               Not String.IsNullOrWhiteSpace(Name)
    End Function

    ''' <summary>Tidies a name typed by the user: trimmed, single line, not too long.</summary>
    Public Shared Function CleanName(typedName As String) As String
        Dim cleaned = If(typedName, String.Empty).Replace(ControlChars.Cr, " "c).Replace(ControlChars.Lf, " "c).Trim()
        If cleaned.Length > MaximumNameLength Then cleaned = cleaned.Substring(0, MaximumNameLength).TrimEnd()
        Return cleaned
    End Function

    ''' <summary>Device names Windows never allows as a file's base name (even with ".json" added).</summary>
    Private Shared ReadOnly ReservedWindowsFileNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    }

    ''' <summary>
    ''' A file name for a profile name: characters Windows doesn't allow in file names become "_",
    ''' e.g. "Coding: fast/short" -> "Coding_ fast_short.json".
    ''' </summary>
    Public Shared Function MakeFileName(profileName As String) As String
        Const ReplacementCharacter As Char = "_"c
        Const ProfileFileExtension As String = ".json"
        Dim invalidCharacters = Path.GetInvalidFileNameChars()
        Dim safeName = New String(CleanName(profileName).Select(Function(character) If(invalidCharacters.Contains(character), ReplacementCharacter, character)).ToArray())
        ' Windows also dislikes names ending in a dot or space, or reserved DOS device names.
        safeName = safeName.TrimEnd("."c, " "c)
        If safeName.Length = 0 Then safeName = "profile"
        If ReservedWindowsFileNames.Contains(safeName) Then safeName = "_" & safeName
        Return safeName & ProfileFileExtension
    End Function

End Class

''' <summary>What kind of entry a PresetChoice is.</summary>
Public Enum PresetChoiceKind
    ''' <summary>"Custom": whatever is set on the pages right now, ready to be saved as a new profile.</summary>
    Custom
    ''' <summary>One of the user's saved profiles (every setting).</summary>
    Profile
    ''' <summary>A model family preset - built in, or from the user's model-defaults.json (Chat / Coding sampling values only).</summary>
    Family
End Enum

''' <summary>One entry of the "Model family or profile" dropdown on the Model Presets page.</summary>
Public Class PresetChoice

    ''' <summary>Text of the Custom entry.</summary>
    Public Const CustomEntryText As String = "Custom - your current settings"
    ''' <summary>Added after a profile's name, so profiles stand out from the built-in families.</summary>
    Public Const ProfileEntrySuffix As String = "   (your profile)"

    Public Property Kind As PresetChoiceKind
    ''' <summary>Set when Kind = Profile.</summary>
    Public Property Profile As ModelProfile
    ''' <summary>Set when Kind = Family.</summary>
    Public Property Family As ModelFamilyPreset

    Public Shared Function ForCustom() As PresetChoice
        Return New PresetChoice With {.Kind = PresetChoiceKind.Custom}
    End Function

    Public Shared Function ForProfile(profile As ModelProfile) As PresetChoice
        Return New PresetChoice With {.Kind = PresetChoiceKind.Profile, .Profile = profile}
    End Function

    Public Shared Function ForFamily(family As ModelFamilyPreset) As PresetChoice
        Return New PresetChoice With {.Kind = PresetChoiceKind.Family, .Family = family}
    End Function

    ''' <summary>The dropdown shows whatever ToString returns.</summary>
    Public Overrides Function ToString() As String
        Select Case Kind
            Case PresetChoiceKind.Profile : Return Profile.Name & ProfileEntrySuffix
            Case PresetChoiceKind.Family : Return Family.Name
            Case Else : Return CustomEntryText
        End Select
    End Function

End Class
