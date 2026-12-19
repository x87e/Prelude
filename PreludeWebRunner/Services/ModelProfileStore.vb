' =====================================================================
'  ModelProfileStore.vb
'  ---------------------------------------------------------------------
'  Reads, saves, deletes, exports and imports model profiles
'  (ModelProfile.vb).
'
'  All of the user's profiles are kept together in ONE file next to the
'  .exe, model-profiles.json (AppPaths.ModelProfilesFile):
'
'      {
'        "kind": "prelude-model-profiles",
'        "formatVersion": 1,
'        "profiles": [ { ...one profile... }, { ...another... } ]
'      }
'
'  Each entry is exactly what Export writes for a single profile, so a
'  profile can be cut from one file and pasted into another by hand.
'
'  The file is only created when the user saves (or imports) their first
'  profile - a fresh copy of Prelude has no profiles file at all.
'
'  Older versions kept one .json file per profile in a "profiles" folder.
'  If model-profiles.json doesn't exist yet but that folder does, its
'  profiles are read once and written into model-profiles.json. The old
'  folder is left exactly as it was, for the user to delete.
'
'  Protecting the user's profiles: if model-profiles.json can't be read
'  (e.g. a hand edit broke the JSON), it is never quietly overwritten.
'  The profiles in it simply aren't shown, and the user is told. If they
'  save a profile anyway, the unreadable file is first renamed to
'  model-profiles.broken-<date and time>.json so nothing in it is lost.
' =====================================================================

Imports System.Globalization
Imports System.IO
Imports System.Runtime.Serialization

''' <summary>The layout of model-profiles.json: a short header, then every profile.</summary>
<DataContract>
Public Class ModelProfilesFile

    ''' <summary>Written into the file, so it can't be mistaken for a single exported profile or any other .json file.</summary>
    Public Const FileKind As String = "prelude-model-profiles"

    ''' <summary>Format of the file. Raise this if the layout ever changes in a way older versions can't read.</summary>
    Public Const CurrentFormatVersion As Integer = 1

    ''' <summary>Always FileKind; checked when the file is read.</summary>
    <DataMember(Name:="kind", Order:=0)>
    Public Property Kind As String = FileKind

    ''' <summary>Always CurrentFormatVersion when saved by this version.</summary>
    <DataMember(Name:="formatVersion", Order:=1)>
    Public Property FormatVersion As Integer = CurrentFormatVersion

    ''' <summary>Every saved profile, sorted by name.</summary>
    <DataMember(Name:="profiles", Order:=2)>
    Public Property Profiles As List(Of ModelProfile)

End Class

Public NotInheritable Class ModelProfileStore

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

#Region "Names and state"

    ''' <summary>Only these files in the old profiles folder are read when moving them into model-profiles.json.</summary>
    Private Const LegacyProfileFilePattern As String = "*.json"

    ''' <summary>
    ''' Name an unreadable model-profiles.json is renamed to before a new one is written; {0} is the
    ''' date and time (BrokenFileTimeFormat), so an earlier kept-aside file is never overwritten.
    ''' </summary>
    Private Const BrokenFileNameFormat As String = "model-profiles.broken-{0}.json"

    ''' <summary>Date and time format used in BrokenFileNameFormat (safe in file names, sorts in order).</summary>
    Private Const BrokenFileTimeFormat As String = "yyyy-MM-dd_HH-mm-ss"

    ''' <summary>The profiles as last read from (or written to) model-profiles.json.</summary>
    Private Shared savedProfiles As New List(Of ModelProfile)()

    ''' <summary>
    ''' True when the last read found model-profiles.json unreadable (or holding entries that couldn't be
    ''' read). The next save then renames that file aside instead of overwriting it.
    ''' </summary>
    Private Shared fileMustBeKeptAside As Boolean

    ''' <summary>A sentence for the user about the last save (e.g. which file an unreadable one was renamed to); see TakeSaveNote.</summary>
    Private Shared saveNote As String = String.Empty

#End Region

#Region "Reading"

    ''' <summary>
    ''' Reads every saved profile, sorted by name. Never throws: anything the user should know about
    ''' (an unreadable file, profiles moved from the old profiles folder) is put in "problems".
    ''' </summary>
    Public Shared Function LoadAll(ByRef problems As String) As List(Of ModelProfile)
        savedProfiles = New List(Of ModelProfile)()
        fileMustBeKeptAside = False

        If File.Exists(AppPaths.ModelProfilesFile) Then
            problems = ReadProfilesFile()
        Else
            problems = MoveLegacyProfilesIntoFile()
        End If

        Return SortedByName(savedProfiles)
    End Function

    ''' <summary>
    ''' Reads model-profiles.json into savedProfiles. Returns a message for the user if the file (or any
    ''' entry in it) couldn't be read, otherwise an empty string.
    ''' </summary>
    Private Shared Function ReadProfilesFile() As String
        Dim profilesFile As ModelProfilesFile
        Try
            profilesFile = JsonFile.Load(Of ModelProfilesFile)(AppPaths.ModelProfilesFile)
        Catch ex As Exception When IsReadProblem(ex)
            fileMustBeKeptAside = True
            Return "model-profiles.json couldn't be read (" & ex.Message & "), so your saved profiles aren't shown. " &
                   "It hasn't been changed - fix it, or if you save a profile now it will be kept as model-profiles.broken-....json."
        End Try

        ' Valid JSON, but not a profiles file (e.g. a single exported profile copied over it).
        If profilesFile Is Nothing OrElse
           Not String.Equals(profilesFile.Kind, ModelProfilesFile.FileKind, StringComparison.Ordinal) OrElse
           profilesFile.Profiles Is Nothing Then
            fileMustBeKeptAside = True
            Return "model-profiles.json isn't a Prelude profiles file, so no profiles are shown. " &
                   "It hasn't been changed - if you save a profile now it will be kept as model-profiles.broken-....json."
        End If

        If profilesFile.FormatVersion > ModelProfilesFile.CurrentFormatVersion Then
            fileMustBeKeptAside = True
            Return "model-profiles.json was created by a newer version of Prelude (format " &
                   profilesFile.FormatVersion.ToString(CultureInfo.InvariantCulture) & "), so no profiles are shown. " &
                   "It hasn't been changed - if you save a profile now it will be kept as model-profiles.broken-....json."
        End If

        Dim unreadableEntryCount = 0
        For Each profile In profilesFile.Profiles
            If profile Is Nothing OrElse Not profile.IsValidProfile() Then
                unreadableEntryCount += 1
            Else
                profile.Name = ModelProfile.CleanName(profile.Name)
                savedProfiles.Add(profile)
            End If
        Next

        If unreadableEntryCount = 0 Then Return String.Empty

        ' Some entries were skipped: saving now would drop them, so the file is kept aside on the next save.
        fileMustBeKeptAside = True
        Return unreadableEntryCount.ToString(CultureInfo.InvariantCulture) & " profile(s) in model-profiles.json couldn't be read and aren't shown. " &
               "If you save a profile now, the current file will be kept as model-profiles.broken-....json first."
    End Function

    ''' <summary>
    ''' One-off move from older versions: reads every profile in the old "profiles" folder and writes them
    ''' all into model-profiles.json. The old folder is not changed. Returns a message for the user
    ''' (empty when there was no old folder).
    ''' </summary>
    Private Shared Function MoveLegacyProfilesIntoFile() As String
        If Not Directory.Exists(AppPaths.LegacyProfilesFolder) Then Return String.Empty

        Dim legacyFiles As String()
        Try
            legacyFiles = Directory.GetFiles(AppPaths.LegacyProfilesFolder, LegacyProfileFilePattern)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return "The old profiles folder couldn't be read: " & ex.Message
        End Try

        Dim skippedFiles As New List(Of String)()
        For Each legacyFile In legacyFiles
            Dim profile = TryReadFile(legacyFile)
            If profile Is Nothing Then
                skippedFiles.Add(Path.GetFileName(legacyFile))
            Else
                savedProfiles.Add(profile)
            End If
        Next

        Dim messages As New List(Of String)()
        If savedProfiles.Count > 0 Then
            Dim countText = savedProfiles.Count.ToString(CultureInfo.InvariantCulture)
            Try
                WriteProfilesFile(savedProfiles)
                messages.Add("Moved " & countText & " profile(s) from the old profiles folder into model-profiles.json. The old folder wasn't changed and can be deleted.")
            Catch ex As Exception When IsWriteProblem(ex)
                ' Still shown (they were read), and the move is tried again next time.
                messages.Add("Your " & countText & " profile(s) from the old profiles folder couldn't be copied into model-profiles.json (" & ex.Message & "). They are shown, and Prelude will try again next time.")
            End Try
        End If
        If skippedFiles.Count > 0 Then
            messages.Add("These files in the old profiles folder aren't Prelude model profiles and were skipped: " & String.Join(", ", skippedFiles))
        End If
        Return String.Join(" ", messages)
    End Function

    ''' <summary>
    ''' Reads one single-profile file (an export, or one from the old profiles folder).
    ''' Returns Nothing if it is missing, invalid or not a profile.
    ''' </summary>
    Public Shared Function TryReadFile(filePath As String) As ModelProfile
        Try
            Dim profile = JsonFile.Load(Of ModelProfile)(filePath)
            If profile Is Nothing OrElse Not profile.IsValidProfile() Then Return Nothing
            profile.Name = ModelProfile.CleanName(profile.Name)
            Return profile
        Catch ex As Exception When IsReadProblem(ex)
            Return Nothing
        End Try
    End Function

#End Region

#Region "Saving, deleting and exporting"

    ''' <summary>
    ''' Saves a profile into model-profiles.json (creating the file if this is the first profile).
    ''' A profile that is already saved (same StoreId) is replaced; any other is added.
    ''' If profile.AutoUseForModelFile is set, any other profile using that model has its auto-use cleared
    ''' in the same atomic file write (its name is returned in takenOverFromName, or Nothing if none).
    ''' Throws IOException / UnauthorizedAccessException if the file can't be written - nothing in memory
    ''' or on disk is changed in that case.
    ''' </summary>
    Public Shared Sub Save(profile As ModelProfile, Optional ByRef takenOverFromName As String = Nothing)
        takenOverFromName = Nothing
        profile.Name = ModelProfile.CleanName(profile.Name)
        profile.Kind = ModelProfile.FileKind
        profile.FormatVersion = ModelProfile.CurrentFormatVersion
        profile.SavedAt = DateTime.Now.ToString(ModelProfile.SavedAtFormat, CultureInfo.InvariantCulture)

        ' Build a clean copy of the list without mutating existing objects in place before the disk write succeeds.
        Dim updatedProfiles As New List(Of ModelProfile)(savedProfiles.Count + 1)
        For Each savedProfile In savedProfiles
            If savedProfile.StoreId = profile.StoreId Then Continue For

            If Not String.IsNullOrEmpty(profile.AutoUseForModelFile) AndAlso
               savedProfile.IsAutoUsedFor(profile.AutoUseForModelFile) Then
                takenOverFromName = savedProfile.Name
                updatedProfiles.Add( New ModelProfile With {
                    .StoreId = savedProfile.StoreId,
                    .Kind = ModelProfile.FileKind,
                    .FormatVersion = ModelProfile.CurrentFormatVersion,
                    .Name = savedProfile.Name,
                    .AutoUseForModelFile = Nothing,
                    .SavedAt = savedProfile.SavedAt,
                    .Settings = savedProfile.Settings.CreateCopy()
                })
            Else
                updatedProfiles.Add(savedProfile)
            End If
        Next
        updatedProfiles.Add(profile)

        WriteProfilesFile(updatedProfiles)
        savedProfiles = updatedProfiles
    End Sub

    ''' <summary>
    ''' Removes a profile from model-profiles.json (nothing happens if it isn't there).
    ''' Throws IOException / UnauthorizedAccessException if the file can't be written.
    ''' </summary>
    Public Shared Sub Delete(profile As ModelProfile)
        If Not savedProfiles.Any(Function(savedProfile) savedProfile.StoreId = profile.StoreId) Then Return
        Dim updatedProfiles = savedProfiles.Where(Function(savedProfile) savedProfile.StoreId <> profile.StoreId).ToList()

        WriteProfilesFile(updatedProfiles)
        savedProfiles = updatedProfiles
    End Sub

    ''' <summary>Writes a copy of one profile to a file of the user's choice (one profile on its own, ready to import elsewhere).</summary>
    Public Shared Sub Export(profile As ModelProfile, exportPath As String)
        JsonFile.Save(exportPath, profile)
    End Sub

    ''' <summary>
    ''' Anything the user should be told about the last save or delete (currently: an unreadable
    ''' model-profiles.json that was renamed aside), or an empty string. Reading it clears it.
    ''' </summary>
    Public Shared Function TakeSaveNote() As String
        Dim note = saveNote
        saveNote = String.Empty
        Return note
    End Function

    ''' <summary>
    ''' Writes the given profiles to model-profiles.json. If the existing file couldn't be read earlier,
    ''' it is renamed aside first so whatever is in it is kept. JsonFile.Save writes a temporary file and
    ''' swaps it in, so a crash mid-save can't leave a damaged file behind.
    ''' </summary>
    Private Shared Sub WriteProfilesFile(profiles As List(Of ModelProfile))
        Dim keptAsideName As String = Nothing
        Dim keptAsidePath As String = Nothing

        If fileMustBeKeptAside AndAlso File.Exists(AppPaths.ModelProfilesFile) Then
            keptAsideName = String.Format(CultureInfo.InvariantCulture, BrokenFileNameFormat, DateTime.Now.ToString(BrokenFileTimeFormat, CultureInfo.InvariantCulture))
            keptAsidePath = Path.Combine(AppPaths.ApplicationFolder, keptAsideName)
            File.Move(AppPaths.ModelProfilesFile, keptAsidePath)
        End If

        Dim profilesFile As New ModelProfilesFile With {
            .Kind = ModelProfilesFile.FileKind,
            .FormatVersion = ModelProfilesFile.CurrentFormatVersion,
            .Profiles = SortedByName(profiles)
        }

        Try
            JsonFile.Save(AppPaths.ModelProfilesFile, profilesFile)
        Catch
            ' If the new file couldn't be written, put the kept-aside file back so nothing changes.
            If keptAsidePath IsNot Nothing AndAlso File.Exists(keptAsidePath) AndAlso Not File.Exists(AppPaths.ModelProfilesFile) Then
                Try
                    File.Move(keptAsidePath, AppPaths.ModelProfilesFile)
                Catch restoreError As Exception
                End Try
            End If
            Throw
        End Try

        If keptAsideName IsNot Nothing Then
            saveNote = "The unreadable model-profiles.json was kept as " & keptAsideName & "."
        End If
        fileMustBeKeptAside = False
    End Sub

#End Region

#Region "Helpers"

    ''' <summary>
    ''' A name not used by any of the given profiles: the name itself if it is free, otherwise
    ''' "name (2)", "name (3)" and so on (kept within ModelProfile.MaximumNameLength so reloading
    ''' never truncates the number off). Used when an imported profile's name is already taken.
    ''' </summary>
    Public Shared Function GetFreeName(wantedName As String, existingProfiles As IEnumerable(Of ModelProfile)) As String
        Dim cleanBase = ModelProfile.CleanName(wantedName)
        Dim isTaken = Function(candidateName As String) existingProfiles.Any(Function(profile) String.Equals(profile.Name, candidateName, StringComparison.CurrentCultureIgnoreCase))
        If Not isTaken(cleanBase) Then Return cleanBase
        Dim copyNumber = 2
        Dim candidate As String
        Do
            Dim suffix = " (" & copyNumber.ToString(CultureInfo.InvariantCulture) & ")"
            Dim maxBaseLength = Math.Max(1, ModelProfile.MaximumNameLength - suffix.Length)
            Dim trimmedBase = If(cleanBase.Length > maxBaseLength, cleanBase.Substring(0, maxBaseLength).TrimEnd(), cleanBase)
            candidate = trimmedBase & suffix
            copyNumber += 1
        Loop While isTaken(candidate)
        Return candidate
    End Function

    ''' <summary>Profiles in name order (the order they are shown and saved in).</summary>
    Private Shared Function SortedByName(profiles As IEnumerable(Of ModelProfile)) As List(Of ModelProfile)
        Return profiles.OrderBy(Function(profile) profile.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
    End Function

    ''' <summary>
    ''' The errors reading a profiles file can produce: missing / locked, no permission, or not valid JSON
    ''' (.NET's JSON reader reports bad JSON as a SerializationException or XmlException).
    ''' </summary>
    Private Shared Function IsReadProblem(ex As Exception) As Boolean
        Return TypeOf ex Is IOException OrElse
               TypeOf ex Is UnauthorizedAccessException OrElse
               TypeOf ex Is SerializationException OrElse
               TypeOf ex Is ArgumentException OrElse
               TypeOf ex Is InvalidCastException OrElse
               TypeOf ex Is System.Xml.XmlException
    End Function

    ''' <summary>The errors writing a profiles file can produce: disk / sharing problems or no permission.</summary>
    Private Shared Function IsWriteProblem(ex As Exception) As Boolean
        Return TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
    End Function

#End Region

End Class
