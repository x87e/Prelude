' =====================================================================
'  LlamaCppInstaller.vb
'  ---------------------------------------------------------------------
'  Downloads official llama.cpp builds for Windows from the ggml-org
'  GitHub releases page and installs them into the "llama" folder.
'
'  Steps:
'    1. Ask GitHub's API for the most recent releases and their file lists,
'       and pick the newest one that has a zip for the chosen build.
'       (GitHub's single "latest" release can't be used: since llama.cpp
'       v1.0.0 (13 Nov 2026) that is the stable tag, which carries no
'       Windows zips - only a nightly-tag.txt naming the numbered build
'       "bNNNN" that has them. The numbered builds are still published.)
'    2. Pick the zip(s) for the chosen build (CUDA builds also need the
'       separate "cudart" runtime zip).
'    3. Download into a work folder next to the target, then check the
'       size and SHA-256 fingerprint against what GitHub publishes, so a
'       damaged or cut-short download is never installed.
'    4. Unzip, then swap the new folder in place of the old one (the old
'       one is kept until the swap succeeds, so a failure leaves the
'       previous install working).
' =====================================================================

Imports System.IO
Imports System.IO.Compression
Imports System.Net
Imports System.Net.Http
Imports System.Runtime.Serialization
Imports System.Security.Cryptography
Imports System.Text.RegularExpressions
Imports System.Threading

#Region "Build options"

''' <summary>One downloadable llama.cpp build type (CPU, Vulkan, CUDA...).</summary>
Public Class LlamaBuildOption

    ' Stable IDs saved in app_config.json.
    Public Const CpuX64Id As String = "cpu-x64"
    Public Const CpuArm64Id As String = "cpu-arm64"
    Public Const VulkanX64Id As String = "vulkan-x64"
    Public Const Cuda12X64Id As String = "cuda12-x64"
    Public Const Cuda13X64Id As String = "cuda13-x64"

    Public Property Id As String
    Public Property DisplayName As String
    ''' <summary>Regular expression matching the main zip's file name on the release page.</summary>
    Public Property MainAssetPattern As String
    ''' <summary>Regular expression for an extra runtime zip (CUDA only); empty if none.</summary>
    Public Property RuntimeAssetPattern As String = String.Empty

    ''' <summary>The dropdown shows whatever ToString returns.</summary>
    Public Overrides Function ToString() As String
        Return DisplayName
    End Function

    ''' <summary>Every build offered in the "Build to download" dropdown.</summary>
    Public Shared ReadOnly Property All As List(Of LlamaBuildOption) = New List(Of LlamaBuildOption) From {
        New LlamaBuildOption With {.Id = CpuX64Id, .DisplayName = "CPU (x64) - works on every PC",
                                   .MainAssetPattern = "^llama-b\d+-bin-win-cpu-x64\.zip$"},
        New LlamaBuildOption With {.Id = VulkanX64Id, .DisplayName = "Vulkan (x64) - AMD / Intel / NVIDIA GPUs",
                                   .MainAssetPattern = "^llama-b\d+-bin-win-vulkan-x64\.zip$"},
        New LlamaBuildOption With {.Id = Cuda12X64Id, .DisplayName = "CUDA 12 (x64) - NVIDIA GPUs",
                                   .MainAssetPattern = "^llama-b\d+-bin-win-cuda-12\.[\d.]+-x64\.zip$",
                                   .RuntimeAssetPattern = "^cudart-llama-bin-win-cuda-12\.[\d.]+-x64\.zip$"},
        New LlamaBuildOption With {.Id = Cuda13X64Id, .DisplayName = "CUDA 13 (x64) - newer NVIDIA drivers",
                                   .MainAssetPattern = "^llama-b\d+-bin-win-cuda-13\.[\d.]+-x64\.zip$",
                                   .RuntimeAssetPattern = "^cudart-llama-bin-win-cuda-13\.[\d.]+-x64\.zip$"},
        New LlamaBuildOption With {.Id = CpuArm64Id, .DisplayName = "CPU (ARM64) - Snapdragon / ARM PCs",
                                   .MainAssetPattern = "^llama-b\d+-bin-win-cpu-arm64\.zip$"}
    }

    ''' <summary>Finds a build by its saved ID (falls back to the CPU build).</summary>
    Public Shared Function FindById(buildId As String) As LlamaBuildOption
        Dim match = All.FirstOrDefault(Function(build) String.Equals(build.Id, buildId, StringComparison.OrdinalIgnoreCase))
        Return If(match, All.First())
    End Function

End Class

#End Region

#Region "GitHub API data (only the fields we use)"

''' <summary>A GitHub release (e.g. tag "b6789", or a stable tag such as "v1.0.0").</summary>
<DataContract>
Public Class GitHubRelease
    <DataMember(Name:="tag_name")> Public Property TagName As String
    <DataMember(Name:="html_url")> Public Property PageUrl As String
    <DataMember(Name:="assets")> Public Property Assets As List(Of GitHubAsset)

    ''' <summary>A numbered build tag: "b" followed by digits, e.g. "b12613".</summary>
    Private Shared ReadOnly BuildTagPattern As New Regex("^b\d+$", RegexOptions.IgnoreCase)

    ''' <summary>Finds the build number inside a llama.cpp zip name, e.g. "llama-b12613-bin-win-cpu-x64.zip" -> 12613.</summary>
    Private Shared ReadOnly AssetBuildNumberPattern As New Regex("^llama-b(\d+)-bin-", RegexOptions.IgnoreCase)

    ''' <summary>
    ''' The numbered build this release contains, e.g. "b12613" - used for "is there an update?" and
    ''' shown to the user. Normally the tag itself; for a release with another kind of tag it is read
    ''' from the zip names. "" if neither says. (Not part of GitHub's data, so not a DataMember.)
    ''' </summary>
    Public ReadOnly Property BuildTag As String
        Get
            If TagName IsNot Nothing AndAlso BuildTagPattern.IsMatch(TagName) Then Return TagName
            If Assets Is Nothing Then Return String.Empty
            For Each asset In Assets
                Dim match = AssetBuildNumberPattern.Match(If(asset.Name, String.Empty))
                If match.Success Then Return "b" & match.Groups(1).Value
            Next
            Return String.Empty
        End Get
    End Property
End Class

''' <summary>One downloadable file attached to a release.</summary>
<DataContract>
Public Class GitHubAsset
    <DataMember(Name:="name")> Public Property Name As String
    <DataMember(Name:="size")> Public Property Size As Long
    <DataMember(Name:="browser_download_url")> Public Property DownloadUrl As String
    ''' <summary>Fingerprint published by GitHub, e.g. "sha256:ab12..." (may be missing on old releases).</summary>
    <DataMember(Name:="digest")> Public Property Digest As String
End Class

''' <summary>Written into the llama folder after installing, so we know which release/build it is.</summary>
<DataContract>
Public Class LlamaInstallInfo
    <DataMember(Name:="releaseTag")> Public Property ReleaseTag As String
    <DataMember(Name:="buildId")> Public Property BuildId As String
    <DataMember(Name:="installedUtc")> Public Property InstalledUtc As String
End Class

''' <summary>Progress reported during a download/install.</summary>
Public Class InstallProgress
    Public Property Message As String
    ''' <summary>0..1, or Nothing when the overall size isn't known.</summary>
    Public Property Fraction As Double?
End Class

#End Region

Public NotInheritable Class LlamaCppInstaller

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

#Region "Constants"

    ''' <summary>
    ''' GitHub API address for the most recent llama.cpp releases (newest first, pre-releases included).
    ''' Not ".../releases/latest": that is now the stable v1.x tag, which has no Windows zips.
    ''' </summary>
    Public Const RecentReleasesApiUrl As String = "https://api.github.com/repos/ggml-org/llama.cpp/releases?per_page=" & RecentReleasesToCheckText
    ''' <summary>How many recent releases are searched for the chosen build (a new build is published several times a day).
    ''' Kept as text because VB constants can't convert a number to text.</summary>
    Private Const RecentReleasesToCheckText As String = "20"
    ''' <summary>Human-readable releases page (opened in the browser).</summary>
    Public Const ReleasesPageUrl As String = "https://github.com/ggml-org/llama.cpp/releases"

    ''' <summary>GitHub's API requires a User-Agent; this identifies the app (no personal details).</summary>
    Private Const UserAgentText As String = "PreludeWebRunner"
    Private Const GitHubJsonMediaType As String = "application/vnd.github+json"

    Private Const DownloadBufferBytes As Integer = 81920
    ''' <summary>How often download progress is reported (avoids flooding the UI).</summary>
    Private Const ProgressIntervalMilliseconds As Integer = 150
    Private Const Sha256DigestPrefix As String = "sha256:"
    ''' <summary>Prefix of the temporary work folder created next to the target folder.</summary>
    Private Const WorkFolderPrefix As String = ".prelude-download-"
    ''' <summary>Pulls the build number out of "llama-server --version" output, e.g. "version: 6789 (abc123)".</summary>
    Private Shared ReadOnly VersionOutputPattern As New Regex("version:\s*(\d+)", RegexOptions.IgnoreCase)
    Private Shared ReadOnly ReleaseTagNumberPattern As New Regex("^b(\d+)$", RegexOptions.IgnoreCase)
    Private Const VersionCheckTimeoutMilliseconds As Integer = 15000

#End Region

    ''' <summary>One shared web client for the whole app run (recommended practice for HttpClient).</summary>
    Private Shared ReadOnly sharedHttpClient As HttpClient = CreateSharedHttpClient()

    Private Shared Function CreateSharedHttpClient() As HttpClient
        ' Keep SystemDefault (0) untouched on .NET 4.8 so Windows negotiates both TLS 1.2 and TLS 1.3;
        ' only add Tls12 if something else has already overridden SystemDefault with an explicit protocol mask.
        If ServicePointManager.SecurityProtocol <> SecurityProtocolType.SystemDefault Then
            ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol Or SecurityProtocolType.Tls12
        End If
        Dim client As New HttpClient()
        ' Large downloads can take a while; cancellation is handled by our own token instead.
        client.Timeout = Timeout.InfiniteTimeSpan
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgentText)
        Return client
    End Function

#Region "Release information"

    ''' <summary>
    ''' Finds the newest llama.cpp release that has a download for this build (and, for CUDA, its
    ''' runtime zip). Throws with a readable message if none of the recent releases has one.
    ''' </summary>
    Public Shared Async Function GetLatestReleaseAsync(build As LlamaBuildOption, cancellation As CancellationToken) As Task(Of GitHubRelease)
        Dim recentReleases = Await GetRecentReleasesAsync(cancellation)

        Dim newestWithBuild = recentReleases.
            Where(Function(release) HasDownloadsFor(release, build)).
            OrderByDescending(Function(release) ParseReleaseNumber(release.BuildTag)).
            FirstOrDefault()

        If newestWithBuild Is Nothing Then
            Throw New InvalidOperationException("None of the " & RecentReleasesToCheckText & " newest llama.cpp releases on GitHub has a '" &
                                                build.DisplayName & "' download. Try another build type, or the GitHub releases page.")
        End If
        Return newestWithBuild
    End Function

    ''' <summary>Asks GitHub for the most recent releases (newest first, including pre-releases).</summary>
    Private Shared Async Function GetRecentReleasesAsync(cancellation As CancellationToken) As Task(Of List(Of GitHubRelease))
        Using request As New HttpRequestMessage(HttpMethod.Get, RecentReleasesApiUrl)
            request.Headers.Accept.ParseAdd(GitHubJsonMediaType)
            Using response = Await sharedHttpClient.SendAsync(request, cancellation)
                response.EnsureSuccessStatusCode()
                Dim json = Await response.Content.ReadAsStringAsync()
                Return If(JsonFile.Parse(Of List(Of GitHubRelease))(json), New List(Of GitHubRelease)())
            End Using
        End Using
    End Function

    ''' <summary>True if the release has the zip(s) this build needs.</summary>
    Private Shared Function HasDownloadsFor(release As GitHubRelease, build As LlamaBuildOption) As Boolean
        Dim mainAsset As GitHubAsset = Nothing
        Dim runtimeAsset As GitHubAsset = Nothing
        Return TrySelectAssets(release, build, mainAsset, runtimeAsset)
    End Function

    ''' <summary>
    ''' Works out which release is installed in a folder: from our install-info file if present,
    ''' otherwise by asking llama-server.exe for its version. Returns e.g. "b6789", or "" if unknown.
    ''' Runs a program, so call it from a background task.
    ''' </summary>
    Public Shared Function GetInstalledReleaseTag(llamaFolder As String) As String
        Dim info = ReadInstallInfo(llamaFolder)
        If info IsNot Nothing AndAlso Not String.IsNullOrEmpty(info.ReleaseTag) Then Return info.ReleaseTag

        Dim serverPath = Path.Combine(llamaFolder, AppPaths.LlamaServerExeName)
        If Not File.Exists(serverPath) Then Return String.Empty

        Try
            Dim output = RunAndCaptureOutput(serverPath, "--version", VersionCheckTimeoutMilliseconds)
            Dim match = VersionOutputPattern.Match(output)
            Return If(match.Success, "b" & match.Groups(1).Value, String.Empty)
        Catch ex As Exception
            Debug.WriteLine("Could not read llama-server version: " & ex.Message)
            Return String.Empty
        End Try
    End Function

    ''' <summary>Reads the install-info file we write after a download (Nothing if absent/unreadable).</summary>
    Public Shared Function ReadInstallInfo(llamaFolder As String) As LlamaInstallInfo
        Dim infoPath = Path.Combine(llamaFolder, AppPaths.InstallInfoFileName)
        If Not File.Exists(infoPath) Then Return Nothing
        Try
            Return JsonFile.Load(Of LlamaInstallInfo)(infoPath)
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>True if release tag A (e.g. "b6800") is newer than B (e.g. "b6789").
    ''' Unknown / unparseable tags count as "not newer".</summary>
    Public Shared Function IsNewerRelease(candidateTag As String, installedTag As String) As Boolean
        Dim candidateNumber = ParseReleaseNumber(candidateTag)
        Dim installedNumber = ParseReleaseNumber(installedTag)
        If candidateNumber < 0 Then Return False
        If installedNumber < 0 Then Return True
        Return candidateNumber > installedNumber
    End Function

    Private Shared Function ParseReleaseNumber(tag As String) As Integer
        Dim match = ReleaseTagNumberPattern.Match(If(tag, String.Empty).Trim())
        Dim number As Integer
        If match.Success AndAlso Integer.TryParse(match.Groups(1).Value, Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, number) Then
            Return number
        End If
        Return -1
    End Function

#End Region

#Region "Download and install"

    ''' <summary>
    ''' Downloads the latest release for the chosen build and installs it into the target folder.
    ''' Returns the installed release tag. Throws with a readable message on failure.
    ''' </summary>
    Public Shared Async Function DownloadAndInstallLatestAsync(build As LlamaBuildOption,
                                                               targetFolder As String,
                                                               progress As IProgress(Of InstallProgress),
                                                               cancellation As CancellationToken) As Task(Of String)
        ReportProgress(progress, "Checking GitHub for the latest llama.cpp release...", Nothing)
        Dim release = Await GetLatestReleaseAsync(build, cancellation)
        Await InstallReleaseAsync(release, build, targetFolder, progress, cancellation)
        Return release.BuildTag
    End Function

    ''' <summary>Downloads, verifies and installs one release.</summary>
    Public Shared Async Function InstallReleaseAsync(release As GitHubRelease,
                                                     build As LlamaBuildOption,
                                                     targetFolder As String,
                                                     progress As IProgress(Of InstallProgress),
                                                     cancellation As CancellationToken) As Task
        Dim mainAsset As GitHubAsset = Nothing
        Dim runtimeAsset As GitHubAsset = Nothing
        If Not TrySelectAssets(release, build, mainAsset, runtimeAsset) Then
            Throw New InvalidOperationException("Release " & release.BuildTag & " has no '" & build.DisplayName &
                                                "' download. Try another build type, or the GitHub releases page.")
        End If

        ' Work next to the target (same drive), so the final folder swap is an instant rename.
        Dim parentFolder = Path.GetDirectoryName(Path.GetFullPath(targetFolder).TrimEnd(Path.DirectorySeparatorChar))
        Dim workFolder = Path.Combine(parentFolder, WorkFolderPrefix & Guid.NewGuid().ToString("N"))
        Dim extractFolder = Path.Combine(workFolder, "extracted")
        Directory.CreateDirectory(extractFolder)

        Try
            ' 1. Main build.
            Dim mainZipPath = Path.Combine(workFolder, mainAsset.Name)
            Await DownloadAssetAsync(mainAsset, mainZipPath, progress, cancellation)
            Await Task.Run(Sub() VerifyDownload(mainAsset, mainZipPath, progress, cancellation), cancellation)
            ReportProgress(progress, "Unzipping " & mainAsset.Name & "...", Nothing)
            Await Task.Run(Sub() ExtractZipSafely(mainZipPath, extractFolder, cancellation), cancellation)

            ' The zip may hold files at its root or in a sub-folder: use wherever llama-server.exe is.
            Dim serverExe = Directory.GetFiles(extractFolder, AppPaths.LlamaServerExeName, SearchOption.AllDirectories).FirstOrDefault()
            If serverExe Is Nothing Then
                Throw New InvalidOperationException(mainAsset.Name & " does not contain " & AppPaths.LlamaServerExeName & ".")
            End If
            Dim builtFolder = Path.GetDirectoryName(serverExe)

            ' 2. CUDA runtime DLLs go into the same folder as llama-server.exe.
            If runtimeAsset IsNot Nothing Then
                Dim runtimeZipPath = Path.Combine(workFolder, runtimeAsset.Name)
                Await DownloadAssetAsync(runtimeAsset, runtimeZipPath, progress, cancellation)
                Await Task.Run(Sub() VerifyDownload(runtimeAsset, runtimeZipPath, progress, cancellation), cancellation)
                ReportProgress(progress, "Unzipping " & runtimeAsset.Name & "...", Nothing)
                Await Task.Run(Sub() ExtractZipSafely(runtimeZipPath, builtFolder, cancellation), cancellation)
            End If

            ' 3. Record what was installed, then swap it into place (off the UI thread).
            Dim info As New LlamaInstallInfo With {
                .ReleaseTag = release.BuildTag,
                .BuildId = build.Id,
                .InstalledUtc = DateTime.UtcNow.ToString("o", Globalization.CultureInfo.InvariantCulture)
            }
            JsonFile.Save(Path.Combine(builtFolder, AppPaths.InstallInfoFileName), info)

            ReportProgress(progress, "Installing...", Nothing)
            Await Task.Run(Sub() ReplaceFolder(builtFolder, targetFolder))
            ReportProgress(progress, "Installed llama.cpp " & release.BuildTag & ".", 1.0)
        Finally
            ' Always tidy up the downloaded zips and temporary files.
            Try
                If Directory.Exists(workFolder) Then Directory.Delete(workFolder, True)
            Catch ex As Exception
                Debug.WriteLine("Could not remove work folder: " & ex.Message)
            End Try
        End Try
    End Function

    ''' <summary>Extracts embedded CUDA version numbers such as "12.4.1" from an asset name (0.0 if none).</summary>
    Private Shared ReadOnly CudaVersionPattern As New Regex("cuda-(\d+(?:\.\d+)+)", RegexOptions.IgnoreCase)

    ''' <summary>
    ''' Picks the main zip (and matching runtime zip, for CUDA) for a build, comparing version numbers
    ''' numerically (so 12.10 beats 12.4) and pairing main + cudart zips of the same CUDA version.
    ''' </summary>
    Private Shared Function TrySelectAssets(release As GitHubRelease,
                                            build As LlamaBuildOption,
                                            ByRef mainAsset As GitHubAsset,
                                            ByRef runtimeAsset As GitHubAsset) As Boolean
        mainAsset = Nothing
        runtimeAsset = Nothing
        If release Is Nothing OrElse release.Assets Is Nothing Then Return False

        Dim mainMatches = MatchingAssetsSortedByVersion(release.Assets, build.MainAssetPattern)
        If mainMatches.Count = 0 Then Return False

        If String.IsNullOrEmpty(build.RuntimeAssetPattern) Then
            mainAsset = mainMatches.Last()
            Return True
        End If

        Dim runtimeMatches = MatchingAssetsSortedByVersion(release.Assets, build.RuntimeAssetPattern)
        If runtimeMatches.Count = 0 Then Return False

        ' Prefer the highest main CUDA build that has a runtime zip with the same major.minor CUDA version.
        For index = mainMatches.Count - 1 To 0 Step -1
            Dim candidateMain = mainMatches(index)
            Dim mainVer = ParseAssetCudaVersion(candidateMain.Name)
            Dim exactRuntime = runtimeMatches.LastOrDefault(Function(rt)
                                                                Dim rtVer = ParseAssetCudaVersion(rt.Name)
                                                                Return rtVer.Major = mainVer.Major AndAlso rtVer.Minor = mainVer.Minor
                                                            End Function)
            If exactRuntime IsNot Nothing Then
                mainAsset = candidateMain
                runtimeAsset = exactRuntime
                Return True
            End If
        Next

        ' Fallback if only major CUDA version matches (e.g. cudart-12.4 with cuda-12.8).
        mainAsset = mainMatches.Last()
        runtimeAsset = runtimeMatches.Last()
        Return True
    End Function

    Private Shared Function MatchingAssetsSortedByVersion(assets As List(Of GitHubAsset), namePattern As String) As List(Of GitHubAsset)
        Dim matcher As New Regex(namePattern, RegexOptions.IgnoreCase)
        Return assets.
            Where(Function(asset) asset IsNot Nothing AndAlso Not String.IsNullOrEmpty(asset.Name) AndAlso matcher.IsMatch(asset.Name)).
            OrderBy(Function(asset) ParseAssetCudaVersion(asset.Name)).
            ThenBy(Function(asset) asset.Name, StringComparer.OrdinalIgnoreCase).
            ToList()
    End Function

    Private Shared Function ParseAssetCudaVersion(assetName As String) As Version
        Dim match = CudaVersionPattern.Match(If(assetName, String.Empty))
        Dim parsed As Version = Nothing
        If match.Success AndAlso Version.TryParse(match.Groups(1).Value, parsed) Then Return parsed
        Return New Version(0, 0)
    End Function

    ''' <summary>Streams a file to disk, reporting progress as it goes.</summary>
    Private Shared Async Function DownloadAssetAsync(asset As GitHubAsset, destinationPath As String,
                                                     progress As IProgress(Of InstallProgress),
                                                     cancellation As CancellationToken) As Task
        Using response = Await sharedHttpClient.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellation)
            response.EnsureSuccessStatusCode()
            Dim totalBytes As Long = If(response.Content.Headers.ContentLength, asset.Size)

            Using source = Await response.Content.ReadAsStreamAsync()
                Using destination As New FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, DownloadBufferBytes, True)
                    Dim buffer(DownloadBufferBytes - 1) As Byte
                    Dim receivedBytes As Long = 0
                    Dim progressTimer = Stopwatch.StartNew()

                    Do
                        Dim bytesRead = Await source.ReadAsync(buffer, 0, buffer.Length, cancellation)
                        If bytesRead = 0 Then Exit Do
                        Await destination.WriteAsync(buffer, 0, bytesRead, cancellation)
                        receivedBytes += bytesRead

                        If progressTimer.ElapsedMilliseconds >= ProgressIntervalMilliseconds Then
                            progressTimer.Restart()
                            Dim fraction As Double? = If(totalBytes > 0, CType(Math.Min(1.0, receivedBytes / CDbl(totalBytes)), Double?), Nothing)
                            Dim sizeProgress = If(totalBytes > 0,
                                                  ModelCatalog.FormatSize(receivedBytes) & " of " & ModelCatalog.FormatSize(totalBytes),
                                                  ModelCatalog.FormatSize(receivedBytes))
                            ReportProgress(progress, "Downloading " & asset.Name & ": " & sizeProgress, fraction)
                        End If
                    Loop
                End Using
            End Using
        End Using
    End Function

    ''' <summary>
    ''' Checks the file is complete (size) and undamaged (SHA-256), comparing with GitHub's published values.
    ''' Throws if either check fails - the file is then never installed.
    ''' </summary>
    Private Shared Sub VerifyDownload(asset As GitHubAsset, filePath As String,
                                      progress As IProgress(Of InstallProgress),
                                      cancellation As CancellationToken)
        cancellation.ThrowIfCancellationRequested()
        ReportProgress(progress, "Checking " & asset.Name & "...", Nothing)

        Dim actualSize = New FileInfo(filePath).Length
        If asset.Size > 0 AndAlso actualSize <> asset.Size Then
            Throw New InvalidOperationException("The download of " & asset.Name & " was incomplete (" &
                                                actualSize & " of " & asset.Size & " bytes). " &
                                                "GitHub may be having problems - please try again later.")
        End If

        If String.IsNullOrEmpty(asset.Digest) OrElse
           Not asset.Digest.StartsWith(Sha256DigestPrefix, StringComparison.OrdinalIgnoreCase) Then Return

        Dim expectedHash = asset.Digest.Substring(Sha256DigestPrefix.Length)
        Dim actualHash As String
        Using hasher = SHA256.Create()
            Using fileStream = File.OpenRead(filePath)
                Dim buffer(DownloadBufferBytes - 1) As Byte
                Do
                    cancellation.ThrowIfCancellationRequested()
                    Dim bytesRead = fileStream.Read(buffer, 0, buffer.Length)
                    If bytesRead <= 0 Then
                        hasher.TransformFinalBlock(buffer, 0, 0)
                        Exit Do
                    End If
                    hasher.TransformBlock(buffer, 0, bytesRead, Nothing, 0)
                Loop
                actualHash = BitConverter.ToString(hasher.Hash).Replace("-", String.Empty)
            End Using
        End Using

        If Not String.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("The download of " & asset.Name & " is damaged (its SHA-256 fingerprint " &
                                                "doesn't match GitHub's). It was not installed - please try again.")
        End If
    End Sub

    ''' <summary>
    ''' Unzips, overwriting existing files, and refuses any entry that would land outside the
    ''' destination folder (protection against malicious "../" paths in a zip).
    ''' </summary>
    Private Shared Sub ExtractZipSafely(zipPath As String, destinationFolder As String, cancellation As CancellationToken)
        Dim destinationRoot = Path.GetFullPath(destinationFolder).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
        Using archive = ZipFile.OpenRead(zipPath)
            For Each entry In archive.Entries
                cancellation.ThrowIfCancellationRequested()
                Dim entryPath = Path.GetFullPath(Path.Combine(destinationRoot, entry.FullName))
                If Not entryPath.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase) Then
                    Throw New InvalidOperationException("Unsafe path in zip file: " & entry.FullName)
                End If

                ' Entries ending in "/" are folders.
                If String.IsNullOrEmpty(entry.Name) Then
                    Directory.CreateDirectory(entryPath)
                Else
                    Directory.CreateDirectory(Path.GetDirectoryName(entryPath))
                    entry.ExtractToFile(entryPath, True)
                End If
            Next
        End Using
    End Sub

    ''' <summary>
    ''' Puts the new folder in place of the old. The old folder is renamed out of the way first and
    ''' only deleted once the new one is in place; if anything fails it is put back.
    ''' </summary>
    Private Shared Sub ReplaceFolder(newFolder As String, targetFolder As String)
        Dim fullTarget = Path.GetFullPath(targetFolder).TrimEnd(Path.DirectorySeparatorChar)
        Dim backupFolder = fullTarget & ".old-" & DateTime.Now.ToString("yyyyMMddHHmmss", Globalization.CultureInfo.InvariantCulture)
        Dim hadPreviousInstall = Directory.Exists(fullTarget)

        If hadPreviousInstall Then
            Try
                Directory.Move(fullTarget, backupFolder)
            Catch ex As IOException
                Throw New InvalidOperationException("The current llama folder is in use (is a model still running, or a file open?). " &
                                                    "Stop the model and close any windows using that folder, then try again.", ex)
            End Try
        End If

        Try
            Directory.Move(newFolder, fullTarget)
        Catch
            ' Put the previous install back so the app keeps working.
            If hadPreviousInstall AndAlso Not Directory.Exists(fullTarget) Then
                Try
                    Directory.Move(backupFolder, fullTarget)
                Catch restoreError As Exception
                    Debug.WriteLine("Could not restore previous llama folder: " & restoreError.Message)
                End Try
            End If
            Throw
        End Try

        If hadPreviousInstall Then
            Try
                Directory.Delete(backupFolder, True)
            Catch ex As Exception
                Debug.WriteLine("Old llama folder left at " & backupFolder & ": " & ex.Message)
            End Try
        End If
    End Sub

    Private Shared Sub ReportProgress(progress As IProgress(Of InstallProgress), message As String, fraction As Double?)
        If progress IsNot Nothing Then progress.Report(New InstallProgress With {.Message = message, .Fraction = fraction})
    End Sub

#End Region

#Region "Running llama-server for information"

    ''' <summary>
    ''' Runs a program hidden, waits for it, and returns everything it printed (normal + error output).
    ''' Used for "--version" and "--help".
    ''' </summary>
    Public Shared Function RunAndCaptureOutput(exePath As String, arguments As String, timeoutMilliseconds As Integer) As String
        Dim startInfo As New ProcessStartInfo(exePath, arguments) With {
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .WorkingDirectory = Path.GetDirectoryName(exePath)
        }

        Using runningProcess = Process.Start(startInfo)
            ' Read both streams at the same time so neither can fill up and block the program.
            Dim outputTask = runningProcess.StandardOutput.ReadToEndAsync()
            Dim errorTask = runningProcess.StandardError.ReadToEndAsync()

            If Not runningProcess.WaitForExit(timeoutMilliseconds) Then
                Try
                    runningProcess.Kill()
                Catch ex As InvalidOperationException
                    ' Already exited between the check and the kill.
                End Try
            End If

            Return outputTask.Result & Environment.NewLine & errorTask.Result
        End Using
    End Function

#End Region

End Class
