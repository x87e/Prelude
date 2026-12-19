' =====================================================================
'  InputRestriction.vb
'  ---------------------------------------------------------------------
'  Attached property that limits what can be typed or pasted into an
'  ordinary TextBox. Use from XAML:
'
'      <TextBox local:InputRestriction.Mode="NumberList" />
'
'  Modes:
'    None         - anything (default)
'    NumberList   - digits, "." and "," only     (e.g. tensor split "3,1")
'    HostAddress  - letters, digits, ".", "-", ":" (IPv4, IPv6 or a host name)
'    Password     - any visible character, but no spaces (safe in an HTTP header)
'
'  (Single numbers use the NumberBox control instead, which also handles
'   minimum / maximum and decimals.)
' =====================================================================

Imports System.Text.RegularExpressions
Imports System.Windows.Input

''' <summary>The kinds of restriction available.</summary>
Public Enum InputRestrictionMode
    None
    NumberList
    HostAddress
    Password
End Enum

Public NotInheritable Class InputRestriction

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>Characters allowed in each mode (as a regular expression for the whole text; \z = true end of text, even after a newline).</summary>
    Private Const NumberListPattern As String = "^[0-9.,]*\z"
    Private Const HostAddressPattern As String = "^[A-Za-z0-9.\-:]*\z"
    ''' <summary>Printable ASCII from "!" to "~" (no spaces or accented characters, which some apps send badly).</summary>
    Private Const PasswordPattern As String = "^[\x21-\x7E]*\z"

#Region "Attached property"

    Public Shared ReadOnly ModeProperty As DependencyProperty =
        DependencyProperty.RegisterAttached("Mode", GetType(InputRestrictionMode), GetType(InputRestriction),
                                            New PropertyMetadata(InputRestrictionMode.None, AddressOf OnModeChanged))

    Public Shared Function GetMode(element As DependencyObject) As InputRestrictionMode
        Return CType(element.GetValue(ModeProperty), InputRestrictionMode)
    End Function

    Public Shared Sub SetMode(element As DependencyObject, value As InputRestrictionMode)
        element.SetValue(ModeProperty, value)
    End Sub

#End Region

#Region "Event wiring"

    ''' <summary>Hooks (or unhooks) the TextBox's input events when the mode is set in XAML.</summary>
    Private Shared Sub OnModeChanged(target As DependencyObject, e As DependencyPropertyChangedEventArgs)
        Dim textInput = TryCast(target, TextBox)
        If textInput Is Nothing Then Return

        ' Always unhook first so handlers are never attached twice.
        RemoveHandler textInput.PreviewTextInput, AddressOf OnPreviewTextInput
        RemoveHandler textInput.PreviewKeyDown, AddressOf OnPreviewKeyDown
        DataObject.RemovePastingHandler(textInput, AddressOf OnPasting)

        If CType(e.NewValue, InputRestrictionMode) = InputRestrictionMode.None Then Return

        AddHandler textInput.PreviewTextInput, AddressOf OnPreviewTextInput
        AddHandler textInput.PreviewKeyDown, AddressOf OnPreviewKeyDown
        DataObject.AddPastingHandler(textInput, AddressOf OnPasting)
    End Sub

    ''' <summary>Blocks typed characters that aren't allowed.</summary>
    Private Shared Sub OnPreviewTextInput(sender As Object, e As TextCompositionEventArgs)
        Dim textInput = DirectCast(sender, TextBox)
        If Not IsAllowed(textInput, GetTextAfterInsert(textInput, e.Text)) Then e.Handled = True
    End Sub

    ''' <summary>Space never goes through PreviewTextInput, so block it here (no mode allows spaces).</summary>
    Private Shared Sub OnPreviewKeyDown(sender As Object, e As KeyEventArgs)
        If e.Key = Key.Space Then e.Handled = True
    End Sub

    ''' <summary>Cancels pastes containing characters that aren't allowed, and strips outer spaces/newlines.</summary>
    Private Shared Sub OnPasting(sender As Object, e As DataObjectPastingEventArgs)
        Dim textInput = DirectCast(sender, TextBox)
        If Not e.DataObject.GetDataPresent(DataFormats.UnicodeText) Then
            e.CancelCommand()
            Return
        End If
        Dim rawText = TryCast(e.DataObject.GetData(DataFormats.UnicodeText), String)
        If rawText Is Nothing Then
            e.CancelCommand()
            Return
        End If
        Dim pastedText = rawText.Trim()
        If Not IsAllowed(textInput, GetTextAfterInsert(textInput, pastedText)) Then
            e.CancelCommand()
            Return
        End If
        If Not String.Equals(rawText, pastedText, StringComparison.Ordinal) Then
            e.DataObject = New DataObject(DataFormats.UnicodeText, pastedText)
        End If
    End Sub

#End Region

#Region "Helpers"

    ''' <summary>Checks the whole resulting text against the box's mode.</summary>
    Private Shared Function IsAllowed(textInput As TextBox, candidateText As String) As Boolean
        Select Case GetMode(textInput)
            Case InputRestrictionMode.NumberList
                Return Regex.IsMatch(candidateText, NumberListPattern)
            Case InputRestrictionMode.HostAddress
                Return Regex.IsMatch(candidateText, HostAddressPattern)
            Case InputRestrictionMode.Password
                Return Regex.IsMatch(candidateText, PasswordPattern)
            Case Else
                Return True
        End Select
    End Function

    ''' <summary>What the text would be if the given text replaced the current selection.</summary>
    Private Shared Function GetTextAfterInsert(textInput As TextBox, insertedText As String) As String
        Dim currentText = textInput.Text
        Dim selectionStart = textInput.SelectionStart
        Return currentText.Substring(0, selectionStart) & insertedText & currentText.Substring(selectionStart + textInput.SelectionLength)
    End Function

#End Region

End Class
