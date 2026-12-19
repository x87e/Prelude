' =====================================================================
'  AppPaths.vb
'  ---------------------------------------------------------------------
'  Every file and folder location the app uses, in one place.
'  "Application folder" = the folder the .exe runs from
'  (bin\Debug or bin\Release when started from Visual Studio).
' =====================================================================

Imports System.IO

Public NotInheritable Class AppPaths

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>Name of the llama.cpp server program inside the llama folder.</summary>
    Public Const LlamaServerExeName As String = "llama-server.exe"

    ''' <summary>Default folder names created next to the .exe.</summary>
    Private Const DefaultLlamaFolderName As String = "llama"
    Private Const DefaultModelsFolderName As String = "models"
    ''' <summary>Where older versions kept one file per model profile (now only read once, to move them into ModelProfilesFileName).</summary>
    Private Const LegacyProfilesFolderName As String = "profiles"

    ''' <summary>JSON files kept next to the .exe.</summary>
    Private Const AppSettingsFileName As String = "app_config.json"
    ''' <summary>Older versions' settings file name (read once if app_config.json doesn't exist yet).</summary>
    Private Const LegacyAppSettingsFileName As String = "app-settings.json"
    Private Const CustomThemesFileName As String = "app_themes.json"
    Private Const ModelDefaultsFileName As String = "model-defaults.json"
    Private Const ModelProfilesFileName As String = "model-profiles.json"
    Private Const WebUiConfigFileName As String = "webui-config.json"
    Private Const McpServersConfigFileName As String = "mcp-servers.json"
    Private Const ApiKeyFileName As String = "broadcast-api-key.txt"
    Private Const LogsFolderName As String = "logs"
    Private Const CrashLogFileName As String = "crash.log"

    ''' <summary>Small file written into the llama folder after a download, recording which release/build it holds.</summary>
    Public Const InstallInfoFileName As String = "prelude-install-info.json"

    ''' <summary>Folder containing PreludeWebRunner.exe.</summary>
    Public Shared ReadOnly Property ApplicationFolder As String
        Get
            Return AppDomain.CurrentDomain.BaseDirectory
        End Get
    End Property

    ''' <summary>Where llama.cpp is downloaded to: "llama" next to the .exe.</summary>
    Public Shared ReadOnly Property DefaultLlamaFolder As String
        Get
            Return Path.Combine(ApplicationFolder, DefaultLlamaFolderName)
        End Get
    End Property

    ''' <summary>Every model profile the user has saved, in one file - see ModelProfileStore. Created when the first profile is saved.</summary>
    Public Shared ReadOnly Property ModelProfilesFile As String
        Get
            Return Path.Combine(ApplicationFolder, ModelProfilesFileName)
        End Get
    End Property

    ''' <summary>Older versions' "profiles" folder (one file per profile). Only read, once, by ModelProfileStore - never created.</summary>
    Public Shared ReadOnly Property LegacyProfilesFolder As String
        Get
            Return Path.Combine(ApplicationFolder, LegacyProfilesFolderName)
        End Get
    End Property

    ''' <summary>Default models folder: "models" next to the .exe.</summary>
    Public Shared ReadOnly Property DefaultModelsFolder As String
        Get
            Return Path.Combine(ApplicationFolder, DefaultModelsFolderName)
        End Get
    End Property

    ''' <summary>App-wide settings (folders, build type, host/port, appearance): "app_config.json" next to the .exe.</summary>
    Public Shared ReadOnly Property AppSettingsFile As String
        Get
            Return Path.Combine(ApplicationFolder, AppSettingsFileName)
        End Get
    End Property

    ''' <summary>Older versions' settings file ("app-settings.json"). Only read once if app_config.json isn't there yet.</summary>
    Public Shared ReadOnly Property LegacyAppSettingsFile As String
        Get
            Return Path.Combine(ApplicationFolder, LegacyAppSettingsFileName)
        End Get
    End Property

    ''' <summary>Optional: user-defined colour themes ("app_themes.json"). Created only when the user chooses Custom and confirms.</summary>
    Public Shared ReadOnly Property CustomThemesFile As String
        Get
            Return Path.Combine(ApplicationFolder, CustomThemesFileName)
        End Get
    End Property

    ''' <summary>Optional: the user's own model presets, added to / replacing the built-in ones - see ModelDefaults. Never created by Prelude.</summary>
    Public Shared ReadOnly Property ModelDefaultsFile As String
        Get
            Return Path.Combine(ApplicationFolder, ModelDefaultsFileName)
        End Get
    End Property

    ''' <summary>Details of any error that made Prelude close unexpectedly (see Application.xaml.vb). Created only when that happens.</summary>
    Public Shared ReadOnly Property CrashLogFile As String
        Get
            Return Path.Combine(ApplicationFolder, LogsFolderName, CrashLogFileName)
        End Get
    End Property

    ''' <summary>Tells llama-server which tool servers to start (Prelude's web tools when Web Access is on).</summary>
    Public Shared ReadOnly Property McpServersConfigFile As String
        Get
            Return Path.Combine(ApplicationFolder, McpServersConfigFileName)
        End Get
    End Property

    ''' <summary>
    ''' Broadcast password handed to llama-server with --api-key-file, so it never appears on the
    ''' command line (where other programs on this PC could read it).
    ''' </summary>
    Public Shared ReadOnly Property ApiKeyFile As String
        Get
            Return Path.Combine(ApplicationFolder, ApiKeyFileName)
        End Get
    End Property

    ''' <summary>Settings handed to llama-server's built-in chat page (currently the system prompt).</summary>
    Public Shared ReadOnly Property WebUiConfigFile As String
        Get
            Return Path.Combine(ApplicationFolder, WebUiConfigFileName)
        End Get
    End Property

End Class
