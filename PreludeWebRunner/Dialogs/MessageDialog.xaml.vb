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

Class MessageDialog

    Private Const DefaultPrimaryText As String = "OK"

    ''' <summary>True if the main button was pressed.</summary>
    Private primaryChosen As Boolean

    Private Sub New(title As String, message As String, primaryText As String, secondaryText As String)
        InitializeComponent()

        Me.Title = title
        dialog_title.Text = title
        dialog_message.Text = message
        dialog_primary_button.Content = primaryText

        ' No second button needed for a simple "OK" message.
        If String.IsNullOrEmpty(secondaryText) Then
            dialog_secondary_button.Visibility = Visibility.Collapsed
        Else
            dialog_secondary_button.Content = secondaryText
        End If
    End Sub

    ''' <summary>Shows the dialog over the owner window and waits for an answer.</summary>
    ''' <returns>True if the primary button was pressed; False for the secondary button, Esc or closing.</returns>
    Public Shared Function ShowMessage(owner As Window, title As String, message As String,
                                          Optional primaryText As String = DefaultPrimaryText,
                                          Optional secondaryText As String = Nothing) As Boolean
        Dim dialog As New MessageDialog(title, message, primaryText, secondaryText)
        If owner IsNot Nothing AndAlso owner.IsVisible Then dialog.Owner = owner
        dialog.ShowDialog()
        Return dialog.primaryChosen
    End Function

    Private Sub OnPrimaryClick(sender As Object, e As RoutedEventArgs) Handles dialog_primary_button.Click
        primaryChosen = True
        Close()
    End Sub

    Private Sub OnSecondaryClick(sender As Object, e As RoutedEventArgs) Handles dialog_secondary_button.Click
        Close()
    End Sub

    ''' <summary>The dialog has no title bar, so it can be dragged by any empty area.</summary>
    Private Sub OnDialogDragAreaMouseDown(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseLeftButtonDown
        DragMove()
    End Sub

End Class
