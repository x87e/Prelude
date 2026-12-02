' =====================================================================
'  LlamaSetupDialog.xaml.vb
'  ---------------------------------------------------------------------
'  Start-up dialog for a missing llama.cpp. "Download for me" runs the
'  whole download/verify/install here with a progress bar; the other
'  choices are handed back to MainWindow through the Choice property.
' =====================================================================

Imports System.Threading
Imports System.Windows.Input

''' <summary>What the user chose in the setup dialog.</summary>
Public Enum LlamaSetupChoice
    NotNow
    Downloaded
    UseOwnFolder
    OpenGitHubPage
End Enum

Class LlamaSetupDialog

    ''' <summary>Settings to read/save the chosen build type.</summary>
    Private ReadOnly settings As AppSettings

    ''' <summary>Set while a download is running, so closing the dialog can cancel it.</summary>
    Private downloadCancellation As CancellationTokenSource

    ''' <summary>The user's choice, read by MainWindow after the dialog closes.</summary>
    Public Property Choice As LlamaSetupChoice = LlamaSetupChoice.NotNow

    ''' <summary>Release tag installed by "Download for me" (empty otherwise).</summary>
    Public Property InstalledReleaseTag As String = String.Empty

    Public Sub New(savedAppSettings As AppSettings)
        InitializeComponent()
        settings = savedAppSettings

        setup_explanation.Text =
            "Prelude uses llama.cpp's llama-server to run models, but it wasn't found in:" & Environment.NewLine &
            settings.GetLlamaFolder() & Environment.NewLine & Environment.NewLine &
            "Prelude can download the official build from github.com/ggml-org/llama.cpp into a folder called " &
            """llama"" next to the program, or you can point it at a llama.cpp folder you already have."

        setup_build_selector.ItemsSource = LlamaBuildOption.All
        setup_build_selector.SelectedItem = LlamaBuildOption.FindById(settings.LlamaBuildId)
    End Sub

#Region "Buttons"

    Private Async Sub OnDownloadClick(sender As Object, e As RoutedEventArgs) Handles setup_download.Click
        Dim build = TryCast(setup_build_selector.SelectedItem, LlamaBuildOption)
        If build Is Nothing Then Return

        ' Remember the build choice for future updates.
        settings.LlamaBuildId = build.Id
        TrySaveSettings()

        SetBusy(True)
        downloadCancellation = New CancellationTokenSource()
        Dim progressReporter As New Progress(Of InstallProgress)(AddressOf ShowProgress)

        Try
            InstalledReleaseTag = Await LlamaCppInstaller.DownloadAndInstallLatestAsync(
                build, AppPaths.DefaultLlamaFolder, progressReporter, downloadCancellation.Token)
            Choice = LlamaSetupChoice.Downloaded
            Close()
        Catch ex As OperationCanceledException
            setup_status.Text = "Download cancelled."
            SetBusy(False)
        Catch ex As Exception
            setup_status.Text = "Download failed: " & ex.Message
            SetBusy(False)
        Finally
            downloadCancellation.Dispose()
            downloadCancellation = Nothing
        End Try
    End Sub

    Private Sub OnUseOwnFolderClick(sender As Object, e As RoutedEventArgs) Handles setup_use_own_folder.Click
        Choice = LlamaSetupChoice.UseOwnFolder
        Close()
    End Sub

    Private Sub OnOpenGitHubClick(sender As Object, e As RoutedEventArgs) Handles setup_open_github.Click
        Choice = LlamaSetupChoice.OpenGitHubPage
        Close()
    End Sub

    ''' <summary>"Not now" also cancels a running download.</summary>
    Private Sub OnNotNowClick(sender As Object, e As RoutedEventArgs) Handles setup_not_now.Click
        If downloadCancellation IsNot Nothing Then
            downloadCancellation.Cancel()
            Return
        End If
        Choice = LlamaSetupChoice.NotNow
        Close()
    End Sub

#End Region

#Region "Helpers"

    ''' <summary>Closing the dialog mid-download cancels the download.</summary>
    Private Sub OnDialogClosing(sender As Object, e As ComponentModel.CancelEventArgs) Handles Me.Closing
        If downloadCancellation IsNot Nothing Then downloadCancellation.Cancel()
    End Sub

    ''' <summary>The dialog has no title bar, so it can be dragged by any empty area.</summary>
    Private Sub OnDialogDragAreaMouseDown(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseLeftButtonDown
        DragMove()
    End Sub

    ''' <summary>While downloading: show progress, disable the other choices, "Not now" becomes "Cancel".</summary>
    Private Sub SetBusy(isBusy As Boolean)
        setup_progress.Visibility = If(isBusy, Visibility.Visible, Visibility.Collapsed)
        setup_download.IsEnabled = Not isBusy
        setup_use_own_folder.IsEnabled = Not isBusy
        setup_open_github.IsEnabled = Not isBusy
        setup_build_selector.IsEnabled = Not isBusy
        setup_not_now.Content = If(isBusy, "Cancel", "Not now")
    End Sub

    ''' <summary>Shows a progress update (called on the UI thread by Progress(Of T)).</summary>
    Private Sub ShowProgress(update As InstallProgress)
        setup_status.Text = update.Message
        setup_progress.IsIndeterminate = Not update.Fraction.HasValue
        If update.Fraction.HasValue Then setup_progress.Value = update.Fraction.Value * setup_progress.Maximum
    End Sub

    Private Sub TrySaveSettings()
        Try
            settings.Save()
        Catch ex As Exception
            Debug.WriteLine("Could not save app settings: " & ex.Message)
        End Try
    End Sub

#End Region

End Class
