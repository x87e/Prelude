' =====================================================================
'  MessageDialog.xaml.vb
'  ---------------------------------------------------------------------
'  Dark message box. Examples:
'
'      MessageDialog.ShowMessage(Me, "No model selected", "Choose a model first.")
'      If MessageDialog.ShowMessage(Me, "Stop the model?", "...", "Stop", "Cancel") Then ...
'
'  Returns True when the main (right-hand) button is pressed.
' =====================================================================

Imports System.Windows.Input

''' <summary>Which button closed a three-button MessageDialog.ShowChoice prompt.</summary>
Public Enum MessageDialogResult
    Cancelled
    Primary
    Secondary
End Enum

Class MessageDialog

    Private Const DefaultPrimaryText As String = "OK"

    ''' <summary>Which choice closed the dialog (Cancelled if closed with Esc / Alt+F4).</summary>
    Private chosenResult As MessageDialogResult = MessageDialogResult.Cancelled

    Private Sub New(title As String, message As String, primaryText As String, secondaryText As String, cancelText As String)
        InitializeComponent()

        Me.Title = title
        dialog_title.Text = title
        dialog_message.Text = message
        dialog_primary_button.Content = primaryText

        Dim scale = ThemeManager.ActiveUiScaleFactor
        If scale <> 1.0 Then
            Width *= scale
            dialog_root.LayoutTransform = New ScaleTransform(scale, scale)
        End If

        Dim hasSecondary = Not String.IsNullOrEmpty(secondaryText)
        Dim hasCancel = Not String.IsNullOrEmpty(cancelText)

        If hasSecondary Then
            dialog_secondary_button.Content = secondaryText
        Else
            dialog_secondary_button.Visibility = Visibility.Collapsed
        End If

        If hasCancel Then
            dialog_cancel_button.Content = cancelText
            dialog_cancel_button.Visibility = Visibility.Visible
            dialog_cancel_button.IsCancel = True
        ElseIf hasSecondary Then
            dialog_secondary_button.IsCancel = True
        End If
    End Sub

    ''' <summary>Shows the dialog over the owner window and waits for an answer.</summary>
    ''' <returns>True if the primary button was pressed; False for the secondary button, Esc or closing.</returns>
    Public Shared Function ShowMessage(owner As Window, title As String, message As String,
                                       Optional primaryText As String = DefaultPrimaryText,
                                       Optional secondaryText As String = Nothing) As Boolean
        Return ShowChoice(owner, title, message, primaryText, secondaryText, Nothing) = MessageDialogResult.Primary
    End Function

    ''' <summary>Shows a two- or three-button dialog where Esc / Cancel is distinct from the secondary action.</summary>
    Public Shared Function ShowChoice(owner As Window, title As String, message As String,
                                      primaryText As String, secondaryText As String, cancelText As String) As MessageDialogResult
        Dim dialog As New MessageDialog(title, message, primaryText, secondaryText, cancelText)
        If owner IsNot Nothing AndAlso owner.IsVisible AndAlso owner.WindowState <> WindowState.Minimized Then
            dialog.Owner = owner
        Else
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen
        End If
        dialog.ShowDialog()
        Return dialog.chosenResult
    End Function

    Private Sub OnPrimaryClick(sender As Object, e As RoutedEventArgs) Handles dialog_primary_button.Click
        ' When primary is the lone "OK" button and also acts as IsCancel, clicking/Enter still reports Primary.
        chosenResult = MessageDialogResult.Primary
        Close()
    End Sub

    Private Sub OnSecondaryClick(sender As Object, e As RoutedEventArgs) Handles dialog_secondary_button.Click
        chosenResult = MessageDialogResult.Secondary
        Close()
    End Sub

    Private Sub OnCancelClick(sender As Object, e As RoutedEventArgs) Handles dialog_cancel_button.Click
        chosenResult = MessageDialogResult.Cancelled
        Close()
    End Sub

    Private Sub OnDialogSourceInitialized(sender As Object, e As EventArgs) Handles Me.SourceInitialized
        WindowBackdrop.ApplyWindows11Frame(Me, useDarkMode:=Not ThemeManager.ActiveIsLightMode)
    End Sub

    Private Sub OnDialogPreviewKeyDown(sender As Object, e As KeyEventArgs) Handles Me.PreviewKeyDown
        If e.Key = Key.Escape Then
            chosenResult = MessageDialogResult.Cancelled
            e.Handled = True
            Close()
        End If
    End Sub

    ''' <summary>The dialog has no title bar, so it can be dragged by any empty area.</summary>
    Private Sub OnDialogDragAreaMouseDown(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseLeftButtonDown
        If e.LeftButton = MouseButtonState.Pressed Then DragMove()
    End Sub

End Class
