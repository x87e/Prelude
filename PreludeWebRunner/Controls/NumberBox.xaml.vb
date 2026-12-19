' =====================================================================
'  NumberBox.xaml.vb
'  ---------------------------------------------------------------------
'  Numbers-only input with up/down buttons.
'
'  Public properties (all usable from XAML):
'    Value          Double? - the number, or Nothing when the box is blank.
'                             Two-way bindable (binds to LaunchSettings).
'    Minimum        lowest allowed value (negative allowed only if < 0)
'    Maximum        highest allowed value
'    Increment      step for the arrows / Up-Down keys
'    DecimalPlaces  0 = whole numbers only
'    DefaultValue   llama.cpp's default: shown as the grey hint while blank,
'                   and used as the starting point when stepping from blank
'    Placeholder    custom grey hint (overrides the "Default: x" text)
'
'  Typing rules: only digits, one decimal point (if DecimalPlaces > 0) and a
'  leading minus sign (if Minimum < 0). Pasted text is checked the same way.
'  The value is clamped to Minimum..Maximum when the box loses focus.
' =====================================================================

Imports System.Globalization
Imports System.Text.RegularExpressions
Imports System.Windows.Input

Class NumberBox

#Region "Constants"

    ''' <summary>All numbers are read and written with "." as the decimal point, whatever the PC's region settings.</summary>
    Private Shared ReadOnly NumberCulture As CultureInfo = CultureInfo.InvariantCulture

    ''' <summary>Text shown before the default value in the grey hint.</summary>
    Private Const DefaultHintPrefix As String = "Default: "

    ''' <summary>Very wide limits used when Minimum / Maximum aren't set.</summary>
    Private Const UnlimitedMinimum As Double = -1000000000.0
    Private Const UnlimitedMaximum As Double = 1000000000.0

    ''' <summary>Step directions for the arrows.</summary>
    Private Const StepUp As Integer = 1
    Private Const StepDown As Integer = -1

#End Region

    ''' <summary>True while code (not the user) is changing the text, so TextChanged doesn't loop back.</summary>
    Private isUpdatingText As Boolean

    ''' <summary>
    ''' Raised when the user finishes changing the value: clicking the up/down arrows, pressing Up/Down
    ''' or Enter, or leaving the box. Not raised when code sets Value directly.
    ''' </summary>
    Public Event ValueCommitted As EventHandler

#Region "Dependency properties"

    Public Shared ReadOnly ValueProperty As DependencyProperty =
        DependencyProperty.Register("Value", GetType(Nullable(Of Double)), GetType(NumberBox),
                                    New FrameworkPropertyMetadata(Nothing,
                                                                  FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                                                                  AddressOf OnValuePropertyChanged))

    Public Shared ReadOnly MinimumProperty As DependencyProperty =
        DependencyProperty.Register("Minimum", GetType(Double), GetType(NumberBox), New PropertyMetadata(UnlimitedMinimum))

    Public Shared ReadOnly MaximumProperty As DependencyProperty =
        DependencyProperty.Register("Maximum", GetType(Double), GetType(NumberBox), New PropertyMetadata(UnlimitedMaximum))

    Public Shared ReadOnly IncrementProperty As DependencyProperty =
        DependencyProperty.Register("Increment", GetType(Double), GetType(NumberBox), New PropertyMetadata(1.0))

    Public Shared ReadOnly DecimalPlacesProperty As DependencyProperty =
        DependencyProperty.Register("DecimalPlaces", GetType(Integer), GetType(NumberBox),
                                    New PropertyMetadata(0, AddressOf OnDecimalPlacesPropertyChanged))

    Public Shared ReadOnly DefaultValueProperty As DependencyProperty =
        DependencyProperty.Register("DefaultValue", GetType(Nullable(Of Double)), GetType(NumberBox),
                                    New PropertyMetadata(Nothing, AddressOf OnHintPropertyChanged))

    Public Shared ReadOnly PlaceholderProperty As DependencyProperty =
        DependencyProperty.Register("Placeholder", GetType(String), GetType(NumberBox),
                                    New PropertyMetadata(String.Empty, AddressOf OnHintPropertyChanged))

    Public Property Value As Double?
        Get
            Return CType(GetValue(ValueProperty), Double?)
        End Get
        Set(newValue As Double?)
            SetValue(ValueProperty, newValue)
        End Set
    End Property

    Public Property Minimum As Double
        Get
            Return CDbl(GetValue(MinimumProperty))
        End Get
        Set(newValue As Double)
            SetValue(MinimumProperty, newValue)
        End Set
    End Property

    Public Property Maximum As Double
        Get
            Return CDbl(GetValue(MaximumProperty))
        End Get
        Set(newValue As Double)
            SetValue(MaximumProperty, newValue)
        End Set
    End Property

    Public Property Increment As Double
        Get
            Return CDbl(GetValue(IncrementProperty))
        End Get
        Set(newValue As Double)
            SetValue(IncrementProperty, newValue)
        End Set
    End Property

    Public Property DecimalPlaces As Integer
        Get
            Return CInt(GetValue(DecimalPlacesProperty))
        End Get
        Set(newValue As Integer)
            SetValue(DecimalPlacesProperty, newValue)
        End Set
    End Property

    Public Property DefaultValue As Double?
        Get
            Return CType(GetValue(DefaultValueProperty), Double?)
        End Get
        Set(newValue As Double?)
            SetValue(DefaultValueProperty, newValue)
        End Set
    End Property

    Public Property Placeholder As String
        Get
            Return CStr(GetValue(PlaceholderProperty))
        End Get
        Set(newValue As String)
            SetValue(PlaceholderProperty, newValue)
        End Set
    End Property

#End Region

#Region "Set-up"

    Public Sub New()
        InitializeComponent()

        ' Check pasted text the same way as typed text.
        DataObject.AddPastingHandler(number_text, AddressOf OnNumberTextPasting)

        UpdatePlaceholder()
    End Sub

#End Region

#Region "Property change callbacks"

    ''' <summary>Value changed (from code, binding, or the arrows): show it in the box.</summary>
    Private Shared Sub OnValuePropertyChanged(target As DependencyObject, e As DependencyPropertyChangedEventArgs)
        Dim box = DirectCast(target, NumberBox)
        box.ShowValueInTextBox()
    End Sub

    ''' <summary>DefaultValue or Placeholder changed: refresh the grey hint.</summary>
    Private Shared Sub OnHintPropertyChanged(target As DependencyObject, e As DependencyPropertyChangedEventArgs)
        Dim box = DirectCast(target, NumberBox)
        box.UpdatePlaceholder()
    End Sub

    ''' <summary>DecimalPlaces changed: re-format both the displayed number and any "Default: x" hint.</summary>
    Private Shared Sub OnDecimalPlacesPropertyChanged(target As DependencyObject, e As DependencyPropertyChangedEventArgs)
        Dim box = DirectCast(target, NumberBox)
        box.UpdatePlaceholder()
        box.ShowValueInTextBox()
    End Sub

#End Region

#Region "Typing, pasting and keys"

    ''' <summary>Blocks any typed character that would make the text an invalid number.</summary>
    Private Sub OnNumberTextPreviewTextInput(sender As Object, e As TextCompositionEventArgs) Handles number_text.PreviewTextInput
        Dim resultingText = GetTextAfterInsert(e.Text)
        If Not IsAllowedPartialNumber(resultingText) Then e.Handled = True
    End Sub

    ''' <summary>Cancels a paste that would make the text an invalid number, and strips outer spaces/newlines.</summary>
    Private Sub OnNumberTextPasting(sender As Object, e As DataObjectPastingEventArgs)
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
        If Not IsAllowedPartialNumber(GetTextAfterInsert(pastedText)) Then
            e.CancelCommand()
            Return
        End If
        If Not String.Equals(rawText, pastedText, StringComparison.Ordinal) Then
            e.DataObject = New DataObject(DataFormats.UnicodeText, pastedText)
        End If
    End Sub

    ''' <summary>Up / Down arrow keys step the value; Space is blocked (it doesn't go through text input checks); Enter commits.</summary>
    Private Sub OnNumberTextPreviewKeyDown(sender As Object, e As KeyEventArgs) Handles number_text.PreviewKeyDown
        Select Case e.Key
            Case Key.Up
                StepValue(StepUp)
                e.Handled = True
            Case Key.Down
                StepValue(StepDown)
                e.Handled = True
            Case Key.Space
                e.Handled = True
            Case Key.Enter
                CommitText()
                e.Handled = True
        End Select
    End Sub

    ''' <summary>While typing: update Value as soon as the text is a complete number (clamping waits until focus leaves).</summary>
    Private Sub OnNumberTextChanged(sender As Object, e As TextChangedEventArgs) Handles number_text.TextChanged
        UpdatePlaceholderVisibility()
        If isUpdatingText Then Return

        Dim typedText = number_text.Text.Trim()
        If typedText.Length = 0 Then
            SetValueWithoutReformatting(Nothing)
            Return
        End If

        Dim parsedNumber As Double
        If Double.TryParse(typedText, NumberStyles.Float, NumberCulture, parsedNumber) Then
            SetValueWithoutReformatting(parsedNumber)
        End If
    End Sub

    ''' <summary>Focus left the box: tidy up the number (clamp, round, reformat).</summary>
    Private Sub OnNumberTextLostFocus(sender As Object, e As KeyboardFocusChangedEventArgs) Handles number_text.LostKeyboardFocus
        CommitText()
    End Sub

#End Region

#Region "Arrow buttons"

    Private Sub OnIncreaseClick(sender As Object, e As RoutedEventArgs) Handles number_increase.Click
        StepValue(StepUp)
    End Sub

    Private Sub OnDecreaseClick(sender As Object, e As RoutedEventArgs) Handles number_decrease.Click
        StepValue(StepDown)
    End Sub

#End Region

#Region "Helpers"

    ''' <summary>
    ''' Moves the value up or down by Increment. Starting from blank, it starts from DefaultValue
    ''' (so pressing "up" on a blank temperature box goes from 0.8 to 0.9, not from 0).
    ''' </summary>
    Private Sub StepValue(direction As Integer)
        Dim startingValue As Double
        If Value.HasValue Then
            startingValue = Value.Value
        ElseIf DefaultValue.HasValue Then
            startingValue = DefaultValue.Value
        Else
            startingValue = Math.Max(Minimum, 0)
        End If

        Value = CleanUpNumber(startingValue + direction * Increment)
        ' Put the caret at the end so further typing continues naturally.
        number_text.CaretIndex = number_text.Text.Length
        RaiseEvent ValueCommitted(Me, EventArgs.Empty)
    End Sub

    ''' <summary>Reads the text as a final number (clamped and rounded), or clears it if it isn't valid.</summary>
    Private Sub CommitText()
        Dim typedText = number_text.Text.Trim()
        Dim parsedNumber As Double

        If typedText.Length > 0 AndAlso Double.TryParse(typedText, NumberStyles.Float, NumberCulture, parsedNumber) Then
            Value = CleanUpNumber(parsedNumber)
        Else
            ' Blank, or an unfinished entry such as "-" or "." : treat as "not set".
            Value = Nothing
        End If

        ' Always reformat, even if Value didn't change (e.g. "0.50" -> "0.5").
        ShowValueInTextBox()
        RaiseEvent ValueCommitted(Me, EventArgs.Empty)
    End Sub

    ''' <summary>Clamps to Minimum..Maximum and rounds to DecimalPlaces.</summary>
    Private Function CleanUpNumber(number As Double) As Double
        Dim clamped = Math.Min(Math.Max(number, Minimum), Maximum)
        Return Math.Round(clamped, DecimalPlaces, MidpointRounding.AwayFromZero)
    End Function

    ''' <summary>Updates Value from typing without rewriting the text the user is in the middle of typing.</summary>
    Private Sub SetValueWithoutReformatting(newValue As Double?)
        isUpdatingText = True
        Try
            Value = newValue
        Finally
            isUpdatingText = False
        End Try
    End Sub

    ''' <summary>Writes the current Value into the text box (blank when Nothing).</summary>
    Private Sub ShowValueInTextBox()
        If isUpdatingText Then Return

        isUpdatingText = True
        Try
            number_text.Text = If(Value.HasValue, FormatForDisplay(Value.Value), String.Empty)
        Finally
            isUpdatingText = False
        End Try
        UpdatePlaceholderVisibility()
    End Sub

    ''' <summary>Formats a number with up to DecimalPlaces decimals and no trailing zeros (0.80 -> "0.8").</summary>
    Private Function FormatForDisplay(number As Double) As String
        Dim formatPattern = If(DecimalPlaces > 0, "0." & New String("#"c, DecimalPlaces), "0")
        Return number.ToString(formatPattern, NumberCulture)
    End Function

    ''' <summary>What the text would be if the given text replaced the current selection.</summary>
    Private Function GetTextAfterInsert(insertedText As String) As String
        Dim currentText = number_text.Text
        Dim selectionStart = number_text.SelectionStart
        Dim selectionLength = number_text.SelectionLength
        Return currentText.Substring(0, selectionStart) & insertedText & currentText.Substring(selectionStart + selectionLength)
    End Function

    ''' <summary>
    ''' True if the text is a number, or the start of one (e.g. "-", "0.", "12").
    ''' Minus sign only allowed when Minimum is below zero; decimal point only when DecimalPlaces > 0.
    ''' </summary>
    Private Function IsAllowedPartialNumber(candidateText As String) As Boolean
        Dim signPart = If(Minimum < 0, "-?", String.Empty)
        Dim decimalPart = If(DecimalPlaces > 0, "(\.\d*)?", String.Empty)
        Dim pattern = "^" & signPart & "\d*" & decimalPart & "\z"
        Return Regex.IsMatch(candidateText, pattern)
    End Function

    ''' <summary>Builds the grey hint: custom Placeholder if given, otherwise "Default: x".</summary>
    Private Sub UpdatePlaceholder()
        If Not String.IsNullOrEmpty(Placeholder) Then
            number_placeholder.Text = Placeholder
        ElseIf DefaultValue.HasValue Then
            number_placeholder.Text = DefaultHintPrefix & FormatForDisplay(DefaultValue.Value)
        Else
            number_placeholder.Text = String.Empty
        End If
        UpdatePlaceholderVisibility()
    End Sub

    ''' <summary>The hint is only visible while the box is empty.</summary>
    Private Sub UpdatePlaceholderVisibility()
        number_placeholder.Visibility = If(number_text.Text.Length = 0, Visibility.Visible, Visibility.Collapsed)
    End Sub

#End Region

End Class
