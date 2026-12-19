' =====================================================================
'  AppSettings.vb
'  ---------------------------------------------------------------------
'  App-wide settings saved in "app_config.json" next to the .exe:
'  which llama.cpp folder and models folder to use, which llama.cpp build
'  to download, the server address, the last model picked, the Web Access
'  and Broadcast options (also read by the built-in web tool server), and
'  the Application page options.
'
'  Secrets (Broadcast password, Brave API key) are written encrypted with
'  SecretProtector (Windows DPAPI). Files from before encryption still
'  load: their plain-text values are read once and re-saved encrypted.
' =====================================================================

Imports System.IO
Imports System.Runtime.Serialization
Imports System.Web.Script.Serialization

<DataContract>
Public Class AppSettings

#Region "Defaults"

    ''' <summary>Written into exported settings files so Import can tell Prelude settings apart from model profiles or other JSON files.</summary>
    Public Const FileKind As String = "prelude-app-settings"

    ''' <summary>Only reachable from this PC (see Broadcast for sharing on the network).</summary>
    Public Const DefaultServerHost As String = "127.0.0.1"
    ''' <summary>The port llama-server has traditionally used. Always passed explicitly, because newer
    ''' llama.cpp versions changed their built-in default.</summary>
    Public Const DefaultServerPort As Integer = 8080
    ''' <summary>Plain CPU build - matches this project's CPU-first aim and works on every PC.</summary>
    Public Const DefaultLlamaBuildId As String = LlamaBuildOption.CpuX64Id

    ' --- Web access defaults ---
    ''' <summary>No API key needed, so web access works straight away.</summary>
    Public Const DefaultWebSearchProvider As String = WebSearchService.DuckDuckGoProviderId
    ''' <summary>Results returned per search: enough to be useful without filling the model's context.</summary>
    Public Const DefaultWebSearchMaxResults As Integer = 5
    ''' <summary>Characters of page text returned per fetched page (roughly 2,000 tokens).</summary>
    Public Const DefaultWebPageMaxCharacters As Integer = 8000

    ' --- Broadcast ---
    ''' <summary>Listen address meaning "every network adapter on this PC", used while Broadcast is on.</summary>
    Public Const BroadcastListenHost As String = "0.0.0.0"

    ' --- Application page ---
    ''' <summary>Unload-when-idle is off unless the user sets a number of minutes.</summary>
    Public Const DefaultIdleStopMinutes As Integer = 0
    ''' <summary>Highest idle limit offered in the UI (24 hours), also protects TimeSpan.FromMinutes from overflow.</summary>
    Public Const MaximumIdleStopMinutes As Integer = 1440

    ''' <summary>
    ''' Raised whenever the window's default size changes, so a remembered position saved with the
    ''' old layout isn't restored. 2 = the 50% wide layout.
    ''' </summary>
    Public Const CurrentWindowLayoutVersion As Integer = 2

#End Region

#Region "Saved values"

    ''' <summary>Identifies exported settings files ("prelude-app-settings"). Optional on disk so older files still load.</summary>
    <DataMember(Name:="kind", Order:=0, EmitDefaultValue:=False)>
    Public Property Kind As String

    ''' <summary>Custom llama.cpp folder chosen by the user. Empty = use the default "llama" folder.</summary>
    <DataMember(Name:="customLlamaFolder")>
    Public Property CustomLlamaFolder As String

    ''' <summary>Custom models folder. Empty = use the default "models" folder.</summary>
    <DataMember(Name:="customModelsFolder")>
    Public Property CustomModelsFolder As String

    ''' <summary>Which llama.cpp build to download (see LlamaBuildOption).</summary>
    <DataMember(Name:="llamaBuild")>
    Public Property LlamaBuildId As String

    ''' <summary>Address llama-server listens on.</summary>
    <DataMember(Name:="serverHost")>
    Public Property ServerHost As String

    ''' <summary>Port llama-server listens on.</summary>
    <DataMember(Name:="serverPort")>
    Public Property ServerPort As Integer

    ''' <summary>Full path of the model last selected, so it's re-selected next time.</summary>
    <DataMember(Name:="lastModelPath")>
    Public Property LastModelPath As String

    ''' <summary>Web Access button state: when on, models are given web search / page fetch tools.</summary>
    <DataMember(Name:="webAccessEnabled")>
    Public Property WebAccessEnabled As Boolean

    ''' <summary>Search provider ID (see WebSearchService).</summary>
    <DataMember(Name:="webSearchProvider")>
    Public Property WebSearchProvider As String

    ''' <summary>Brave Search API key (only used with the Brave provider). Saved encrypted (see the Secrets region).</summary>
    Public Property BraveApiKey As String

    ''' <summary>Address of a SearXNG instance, e.g. http://127.0.0.1:8888 (only used with the SearXNG provider).</summary>
    <DataMember(Name:="searxngUrl")>
    Public Property SearxngUrl As String

    ''' <summary>How many results a search returns.</summary>
    <DataMember(Name:="webSearchMaxResults")>
    Public Property WebSearchMaxResults As Integer

    ''' <summary>Maximum characters of text returned when the model reads a page.</summary>
    <DataMember(Name:="webPageMaxCharacters")>
    Public Property WebPageMaxCharacters As Integer

    ''' <summary>Allow the model to open addresses on this PC / your local network (router pages etc.). Off for safety.</summary>
    <DataMember(Name:="webAllowPrivateAddresses")>
    Public Property WebAllowPrivateAddresses As Boolean

    ''' <summary>Broadcast button state: when on, other devices on the network can use the running model.</summary>
    <DataMember(Name:="broadcastEnabled")>
    Public Property BroadcastEnabled As Boolean

    ''' <summary>Require the password (llama-server API key) from other devices. On by default.</summary>
    <DataMember(Name:="broadcastRequirePassword")>
    Public Property BroadcastRequirePassword As Boolean

    ''' <summary>The Broadcast password. Saved encrypted (see the Secrets region).</summary>
    Public Property BroadcastPassword As String

#End Region

#Region "Saved values: Application page"

    ' --- Startup & closing ---

    ''' <summary>When Windows starts Prelude at sign-in, open minimised (to the tray if that's on).</summary>
    <DataMember(Name:="startMinimised")>
    Public Property StartMinimised As Boolean

    ''' <summary>Run the last selected model as soon as Prelude opens.</summary>
    <DataMember(Name:="loadLastModelOnStartup")>
    Public Property LoadLastModelOnStartup As Boolean

    ''' <summary>What closing the window does (ApplicationOptions.CloseExits / CloseToTray).</summary>
    <DataMember(Name:="closeBehaviour")>
    Public Property CloseBehaviour As String

    ''' <summary>Ask before exiting while a model is loaded or running.</summary>
    <DataMember(Name:="confirmExitWhileRunning")>
    Public Property ConfirmExitWhileRunning As Boolean

    ''' <summary>Re-open at the last position / width / Advanced Settings section.</summary>
    <DataMember(Name:="rememberWindowPosition")>
    Public Property RememberWindowPosition As Boolean

    ''' <summary>True once a window position has been saved (the three values below are then valid).</summary>
    <DataMember(Name:="hasSavedWindowPosition")>
    Public Property HasSavedWindowPosition As Boolean

    ''' <summary>Last window position and width, in WPF units (DIPs). Top is the compact window's top.</summary>
    <DataMember(Name:="windowLeft")>
    Public Property WindowLeft As Double
    <DataMember(Name:="windowTop")>
    Public Property WindowTop As Double
    <DataMember(Name:="windowWidth")>
    Public Property WindowWidth As Double

    ''' <summary>Which layout the saved position belongs to (see CurrentWindowLayoutVersion; 0 = older files).</summary>
    <DataMember(Name:="windowLayoutVersion")>
    Public Property WindowLayoutVersion As Integer

    ''' <summary>x:Name of the last Advanced Settings section shown (e.g. "nav_sampling").</summary>
    <DataMember(Name:="lastSection")>
    Public Property LastSectionName As String

    ' --- System tray & notifications ---

    ''' <summary>Minimising hides Prelude in the system tray instead of the taskbar.</summary>
    <DataMember(Name:="minimiseToTray")>
    Public Property MinimiseToTray As Boolean

    ''' <summary>Show Windows notifications (model loaded / stopped, idle unload, updates).</summary>
    <DataMember(Name:="showNotifications")>
    Public Property ShowNotifications As Boolean

    ' --- While a model runs ---

    ''' <summary>llama-server process priority (ApplicationOptions.Priority*).</summary>
    <DataMember(Name:="serverPriority")>
    Public Property ServerPriority As String

    ''' <summary>Stop Windows sleeping while a model is loaded.</summary>
    <DataMember(Name:="keepAwakeWhileRunning")>
    Public Property KeepAwakeWhileRunning As Boolean

    ''' <summary>Unload the model after this many idle minutes (0 = never).</summary>
    <DataMember(Name:="idleStopMinutes")>
    Public Property IdleStopMinutes As Integer

    ''' <summary>Open the chat page as soon as the model has loaded.</summary>
    <DataMember(Name:="openChatWhenLoaded")>
    Public Property OpenChatWhenLoaded As Boolean

    ''' <summary>
    ''' Open the chat page as a normal tab in the default browser. Off (the default) = open it in its own
    ''' window (Edge / Chrome app mode). Replaces the older "openChatAsAppWindow" setting, which had the
    ''' opposite meaning and is simply ignored if still in the file.
    ''' </summary>
    <DataMember(Name:="openChatInDefaultBrowser")>
    Public Property OpenChatInDefaultBrowser As Boolean

    ''' <summary>What to do when a change needs the running model restarted (ApplicationOptions.Restart*).</summary>
    <DataMember(Name:="restartBehaviour")>
    Public Property RestartBehaviour As String

    ' --- Appearance ---

    ''' <summary>Name of the colour theme (a theme file's "name"; "Dark" is built in).</summary>
    <DataMember(Name:="theme")>
    Public Property ThemeName As String

    ''' <summary>Show the large llama logo on the left of the main window (the title-bar icon always shows). Off by default.</summary>
    <DataMember(Name:="showLogo")>
    Public Property ShowLogo As Boolean

    ''' <summary>Interface size in percent (80 - 150).</summary>
    <DataMember(Name:="uiScalePercent")>
    Public Property UiScalePercent As Integer

    ' --- Model list ---

    ''' <summary>Show tidied model names (True) or the plain file names (False).</summary>
    <DataMember(Name:="cleanModelNames")>
    Public Property UseCleanModelNames As Boolean

    ''' <summary>Show each model's file size after its name.</summary>
    <DataMember(Name:="showModelSizes")>
    Public Property ShowModelSizes As Boolean

    ''' <summary>Model list order (ApplicationOptions.SortBy*).</summary>
    <DataMember(Name:="modelSortOrder")>
    Public Property ModelSortOrder As String

    ''' <summary>Paths of recently run models, most recent first (for "Recently used" ordering).</summary>
    <DataMember(Name:="recentModels")>
    Public Property RecentModelPaths As List(Of String)

    ' --- Updates & logs ---

    ''' <summary>How often to check GitHub for a newer llama.cpp on start-up (ApplicationOptions.UpdateCheck*).</summary>
    <DataMember(Name:="updateCheck")>
    Public Property UpdateCheckFrequency As String

    ''' <summary>When the last automatic update check ran (UTC, round-trip "o" format; empty = never).</summary>
    <DataMember(Name:="lastUpdateCheckUtc")>
    Public Property LastUpdateCheckUtc As String

    ''' <summary>Copy the Server Log into logs\llama-server.log.</summary>
    <DataMember(Name:="saveServerLogToFile")>
    Public Property SaveServerLogToFile As Boolean

#End Region

#Region "Secrets (saved encrypted)"

    ' The JSON file never holds the password / key as plain text. These private members are what
    ' the JSON reader/writer actually sees; the public BraveApiKey / BroadcastPassword are the
    ' decrypted values the rest of the app uses. EmitDefaultValue:=False leaves a member out of the
    ' file entirely when it is empty.

    ''' <summary>Encrypted Brave API key, as written to / read from the file.</summary>
    <DataMember(Name:="braveApiKeyProtected", EmitDefaultValue:=False)>
    Private Property BraveApiKeyProtected As String
        Get
            Return SecretProtector.Protect(BraveApiKey)
        End Get
        Set(protectedValue As String)
            BraveApiKey = SecretProtector.Unprotect(protectedValue)
        End Set
    End Property

    ''' <summary>Encrypted Broadcast password, as written to / read from the file.</summary>
    <DataMember(Name:="broadcastPasswordProtected", EmitDefaultValue:=False)>
    Private Property BroadcastPasswordProtected As String
        Get
            Return SecretProtector.Protect(BroadcastPassword)
        End Get
        Set(protectedValue As String)
            BroadcastPassword = SecretProtector.Unprotect(protectedValue)
        End Set
    End Property

    ''' <summary>Plain-text key from settings files saved before encryption. Read only - always written as empty (left out).</summary>
    <DataMember(Name:="braveApiKey", EmitDefaultValue:=False)>
    Private Property LegacyPlainBraveApiKey As String

    ''' <summary>Plain-text password from settings files saved before encryption. Read only - always written as empty (left out).</summary>
    <DataMember(Name:="broadcastPassword", EmitDefaultValue:=False)>
    Private Property LegacyPlainBroadcastPassword As String

    ''' <summary>
    ''' After reading a file: adopt any old plain-text secrets (they are written back encrypted on the
    ''' next save) and make sure nothing is left as Nothing.
    ''' </summary>
    <OnDeserialized>
    Private Sub OnDeserialized(context As StreamingContext)
        ' An older file still holding a plain-text secret: use it, and flag the file for re-saving encrypted.
        needsResaveAfterLoad = Not String.IsNullOrEmpty(LegacyPlainBraveApiKey) OrElse
                               Not String.IsNullOrEmpty(LegacyPlainBroadcastPassword)
        If Not String.IsNullOrEmpty(LegacyPlainBraveApiKey) Then BraveApiKey = LegacyPlainBraveApiKey
        If Not String.IsNullOrEmpty(LegacyPlainBroadcastPassword) Then BroadcastPassword = LegacyPlainBroadcastPassword
        LegacyPlainBraveApiKey = Nothing
        LegacyPlainBroadcastPassword = Nothing

        If BraveApiKey Is Nothing Then BraveApiKey = String.Empty
        If BroadcastPassword Is Nothing Then BroadcastPassword = String.Empty
        If RecentModelPaths Is Nothing Then RecentModelPaths = New List(Of String)()
        NormaliseApplicationOptions()
    End Sub

    ''' <summary>True if the file still had a plain-text secret (so it should be re-saved encrypted).</summary>
    Public ReadOnly Property NeedsEncryptionUpgrade As Boolean
        Get
            Return needsResaveAfterLoad
        End Get
    End Property

    ''' <summary>Set by OnDeserialized when the file just read held a plain-text secret.</summary>
    Private needsResaveAfterLoad As Boolean

#End Region

#Region "Creation, loading and saving"

    Public Sub New()
        ApplyDefaults()
    End Sub

    ''' <summary>
    ''' The JSON reader doesn't run the constructor, so defaults are applied here before reading;
    ''' anything present in the file then overwrites them.
    ''' </summary>
    <OnDeserializing>
    Private Sub OnDeserializing(context As StreamingContext)
        ApplyDefaults()
    End Sub

    Private Sub ApplyDefaults()
        ApplyConnectionDefaults()
        ResetApplicationOptions()
    End Sub

    ''' <summary>Defaults for everything except the Application page.</summary>
    Private Sub ApplyConnectionDefaults()
        CustomLlamaFolder = String.Empty
        CustomModelsFolder = String.Empty
        LlamaBuildId = DefaultLlamaBuildId
        ServerHost = DefaultServerHost
        ServerPort = DefaultServerPort
        LastModelPath = String.Empty
        WebAccessEnabled = False
        WebSearchProvider = DefaultWebSearchProvider
        BraveApiKey = String.Empty
        SearxngUrl = String.Empty
        WebSearchMaxResults = DefaultWebSearchMaxResults
        WebPageMaxCharacters = DefaultWebPageMaxCharacters
        WebAllowPrivateAddresses = False
        BroadcastEnabled = False
        BroadcastRequirePassword = True
        BroadcastPassword = String.Empty
        HasSavedWindowPosition = False
        WindowLeft = 0
        WindowTop = 0
        WindowWidth = 0
        WindowLayoutVersion = 0
        LastSectionName = String.Empty
        RecentModelPaths = New List(Of String)()
        LastUpdateCheckUtc = String.Empty
    End Sub

    ''' <summary>
    ''' Puts every Application-page option back to its default ("Reset these options").
    ''' Folders, Web Access, Broadcast, the saved window position and the model history are not touched.
    ''' </summary>
    Public Sub ResetApplicationOptions()
        StartMinimised = False
        LoadLastModelOnStartup = False
        CloseBehaviour = ApplicationOptions.CloseExits
        ConfirmExitWhileRunning = True
        RememberWindowPosition = True
        MinimiseToTray = False
        ShowNotifications = True
        ServerPriority = ApplicationOptions.PriorityNormal
        KeepAwakeWhileRunning = True
        IdleStopMinutes = DefaultIdleStopMinutes
        OpenChatWhenLoaded = False
        OpenChatInDefaultBrowser = False
        RestartBehaviour = ApplicationOptions.RestartAsk
        UiScalePercent = ApplicationOptions.DefaultUiScalePercent
        ThemeName = ThemeManager.StartingThemeName
        ShowLogo = False   ' Off for new users; whatever they choose on the Application page is saved from then on.
        UseCleanModelNames = True
        ShowModelSizes = False
        ModelSortOrder = ApplicationOptions.SortByName
        UpdateCheckFrequency = ApplicationOptions.UpdateCheckWeekly
        SaveServerLogToFile = False
    End Sub

    ''' <summary>Replaces any unknown / out-of-range values (e.g. from a hand-edited file) with defaults.</summary>
    Private Sub NormaliseApplicationOptions()
        ServerHost = If(String.IsNullOrWhiteSpace(ServerHost), DefaultServerHost, ServerHost.Trim())
        If ServerPort < 1 OrElse ServerPort > 65535 Then ServerPort = DefaultServerPort
        LlamaBuildId = LlamaBuildOption.FindById(LlamaBuildId).Id
        WebSearchProvider = WebSearchProviderOption.FindById(WebSearchProvider).Id
        If WebSearchMaxResults < WebSearchService.MinimumResults OrElse WebSearchMaxResults > WebSearchService.MaximumResults Then
            WebSearchMaxResults = DefaultWebSearchMaxResults
        End If
        If WebPageMaxCharacters < WebSearchService.MinimumPageCharacters OrElse WebPageMaxCharacters > WebSearchService.MaximumPageCharacters Then
            WebPageMaxCharacters = DefaultWebPageMaxCharacters
        End If

        CloseBehaviour = ApplicationOptions.ValidOrDefault(ApplicationOptions.CloseBehaviourChoices, CloseBehaviour, ApplicationOptions.CloseExits)
        ServerPriority = ApplicationOptions.ValidOrDefault(ApplicationOptions.PriorityChoices, ServerPriority, ApplicationOptions.PriorityNormal)
        RestartBehaviour = ApplicationOptions.ValidOrDefault(ApplicationOptions.RestartBehaviourChoices, RestartBehaviour, ApplicationOptions.RestartAsk)
        ModelSortOrder = ApplicationOptions.ValidOrDefault(ApplicationOptions.ModelSortChoices, ModelSortOrder, ApplicationOptions.SortByName)
        UpdateCheckFrequency = ApplicationOptions.ValidOrDefault(ApplicationOptions.UpdateCheckChoices, UpdateCheckFrequency, ApplicationOptions.UpdateCheckWeekly)
        UiScalePercent = ApplicationOptions.NormaliseUiScale(UiScalePercent)
        IdleStopMinutes = Math.Min(Math.Max(0, IdleStopMinutes), MaximumIdleStopMinutes)
        If CustomLlamaFolder Is Nothing Then CustomLlamaFolder = String.Empty
        If CustomModelsFolder Is Nothing Then CustomModelsFolder = String.Empty
        If LastModelPath Is Nothing Then LastModelPath = String.Empty
        If SearxngUrl Is Nothing Then SearxngUrl = String.Empty
        If LastSectionName Is Nothing Then LastSectionName = String.Empty
        If LastUpdateCheckUtc Is Nothing Then LastUpdateCheckUtc = String.Empty
    End Sub

    ''' <summary>Adds a model to the front of the recently-used list (no duplicates, limited length).</summary>
    Public Sub RememberRecentModel(modelPath As String)
        If String.IsNullOrEmpty(modelPath) Then Return
        RecentModelPaths.RemoveAll(Function(existing) String.Equals(existing, modelPath, StringComparison.OrdinalIgnoreCase))
        RecentModelPaths.Insert(0, modelPath)
        If RecentModelPaths.Count > ApplicationOptions.RecentModelsToRemember Then
            RecentModelPaths.RemoveRange(ApplicationOptions.RecentModelsToRemember,
                                         RecentModelPaths.Count - ApplicationOptions.RecentModelsToRemember)
        End If
    End Sub

    ''' <summary>
    ''' Loads app_config.json (or migrates an older app-settings.json if app_config.json doesn't exist
    ''' yet), or returns defaults if neither exists or can't be read.
    ''' An older file with plain-text secrets is re-saved straight away so they are encrypted on disk.
    ''' </summary>
    Public Shared Function LoadOrDefault() As AppSettings
        Try
            If File.Exists(AppPaths.AppSettingsFile) Then
                Dim loaded = JsonFile.Load(Of AppSettings)(AppPaths.AppSettingsFile)
                If loaded.NeedsEncryptionUpgrade Then TryResave(loaded)
                Return loaded
            End If

            ' One-time migration from the older app-settings.json name (leaves the old file untouched).
            If File.Exists(AppPaths.LegacyAppSettingsFile) Then
                Dim migrated = JsonFile.Load(Of AppSettings)(AppPaths.LegacyAppSettingsFile)
                TryResave(migrated)
                Return migrated
            End If
        Catch ex As Exception
            ' A damaged file shouldn't stop the app starting; fall back to defaults (it is rewritten on next save).
            Debug.WriteLine("Could not read app settings: " & ex.Message)
        End Try
        Return New AppSettings()
    End Function

    ''' <summary>Writes app_config.json. Failures are reported to the caller.</summary>
    Public Sub Save()
        JsonFile.Save(AppPaths.AppSettingsFile, Me)
    End Sub

    ''' <summary>Saves, ignoring failures (used for the one-off encryption upgrade while loading).</summary>
    Private Shared Sub TryResave(settings As AppSettings)
        Try
            settings.Save()
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Debug.WriteLine("Could not re-save app settings with encrypted secrets: " & ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' A copy of these settings that is safe to give to another PC: no password, no API key, no
    ''' window position and no local model file history (all specific to this PC / Windows account).
    ''' </summary>
    Public Function CreateExportCopy() As AppSettings
        Dim exportCopy = JsonFile.Parse(Of AppSettings)(JsonFile.ToJsonText(Me))
        exportCopy.Kind = FileKind
        exportCopy.BraveApiKey = String.Empty
        exportCopy.BroadcastPassword = String.Empty
        exportCopy.LastModelPath = String.Empty
        exportCopy.RecentModelPaths = New List(Of String)()
        exportCopy.HasSavedWindowPosition = False
        exportCopy.WindowLeft = 0
        exportCopy.WindowTop = 0
        exportCopy.WindowWidth = 0
        exportCopy.LastUpdateCheckUtc = String.Empty
        Return exportCopy
    End Function

    ''' <summary>Known property names used to recognise settings files exported before the "kind" field existed.</summary>
    Private Shared ReadOnly KnownLegacySettingsKeys As New HashSet(Of String)(StringComparer.Ordinal) From {
        "serverHost", "serverPort", "llamaBuild", "theme", "uiScalePercent",
        "closeBehaviour", "webAccessEnabled", "broadcastEnabled", "customModelsFolder", "customLlamaFolder"
    }

    ''' <summary>
    ''' Checks that a JSON file is really Prelude application settings (and not a model profile,
    ''' model-defaults.json, or an unrelated file) before Import replaces the user's settings.
    ''' </summary>
    Public Shared Function IsValidSettingsJson(jsonText As String, ByRef problem As String) As Boolean
        problem = String.Empty
        Dim fields As Dictionary(Of String, Object)
        Try
            fields = TryCast(New JavaScriptSerializer() With {.MaxJsonLength = Integer.MaxValue}.DeserializeObject(jsonText), Dictionary(Of String, Object))
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException
            problem = "That file isn't valid JSON (" & ex.Message & ")."
            Return False
        End Try

        If fields Is Nothing Then
            problem = "That file isn't a Prelude settings file."
            Return False
        End If

        Dim kindObject As Object = Nothing
        If fields.TryGetValue("kind", kindObject) Then
            Dim kindText = TryCast(kindObject, String)
            If String.Equals(kindText, FileKind, StringComparison.Ordinal) Then Return True
            If String.Equals(kindText, ModelProfile.FileKind, StringComparison.Ordinal) OrElse
               String.Equals(kindText, ModelProfilesFile.FileKind, StringComparison.Ordinal) Then
                problem = "That file is a model profile, not Prelude application settings. Import it on the Model Presets page instead."
                Return False
            End If
            problem = "That file isn't a Prelude settings file."
            Return False
        End If

        If fields.Keys.Any(Function(key) KnownLegacySettingsKeys.Contains(key)) Then Return True

        problem = "That file doesn't contain Prelude application settings."
        Return False
    End Function

#End Region

#Region "Resolved folders"

    ''' <summary>The llama.cpp folder actually in use (custom if set, otherwise the default).</summary>
    Public Function GetLlamaFolder() As String
        Return If(String.IsNullOrWhiteSpace(CustomLlamaFolder), AppPaths.DefaultLlamaFolder, CustomLlamaFolder)
    End Function

    ''' <summary>The models folder actually in use (custom if set, otherwise the default).</summary>
    Public Function GetModelsFolder() As String
        Return If(String.IsNullOrWhiteSpace(CustomModelsFolder), AppPaths.DefaultModelsFolder, CustomModelsFolder)
    End Function

    ''' <summary>Full path to llama-server.exe in the folder in use.</summary>
    Public Function GetLlamaServerPath() As String
        Return Path.Combine(GetLlamaFolder(), AppPaths.LlamaServerExeName)
    End Function

    ''' <summary>True if the custom llama folder is in use.</summary>
    Public ReadOnly Property IsUsingCustomLlamaFolder As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(CustomLlamaFolder)
        End Get
    End Property

    ''' <summary>
    ''' The address llama-server actually listens on: every network adapter while Broadcast is on,
    ''' otherwise the Address set on the llama.cpp &amp; Folders page.
    ''' </summary>
    Public Function GetEffectiveServerHost() As String
        Return If(BroadcastEnabled, BroadcastListenHost, ServerHost)
    End Function

    ''' <summary>The password to enforce, or "" when Broadcast is off or open (no password).</summary>
    Public Function GetEffectiveBroadcastPassword() As String
        If Not BroadcastEnabled OrElse Not BroadcastRequirePassword Then Return String.Empty
        Return If(BroadcastPassword, String.Empty).Trim()
    End Function

    ''' <summary>True if the custom models folder is in use.</summary>
    Public ReadOnly Property IsUsingCustomModelsFolder As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(CustomModelsFolder)
        End Get
    End Property

#End Region

End Class
