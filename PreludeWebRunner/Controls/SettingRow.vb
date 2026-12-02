' =====================================================================
'  SettingRow.vb
'  ---------------------------------------------------------------------
'  One row on a settings page: a label and a short description on the
'  left, and the input control (the row's content) on the right.
'
'      <local:SettingRow Label="Temperature"
'                        Description="Higher = more creative, lower = more focused.">
'          <local:NumberBox ... />
'      </local:SettingRow>
'
'  Its look is defined by the "local:SettingRow" style in DarkTheme.xaml.
' =====================================================================

Public Class SettingRow
    Inherits ContentControl

    ''' <summary>Setting name shown on the left.</summary>
    Public Shared ReadOnly LabelProperty As DependencyProperty =
        DependencyProperty.Register("Label", GetType(String), GetType(SettingRow), New PropertyMetadata(String.Empty))

    ''' <summary>One-line explanation under the name (hidden when empty).</summary>
    Public Shared ReadOnly DescriptionProperty As DependencyProperty =
        DependencyProperty.Register("Description", GetType(String), GetType(SettingRow), New PropertyMetadata(String.Empty))

    ''' <summary>Width of the input column on the right (the theme sets the usual width).</summary>
    Public Shared ReadOnly ControlWidthProperty As DependencyProperty =
        DependencyProperty.Register("ControlWidth", GetType(Double), GetType(SettingRow), New PropertyMetadata(Double.NaN))

    Public Property Label As String
        Get
            Return CStr(GetValue(LabelProperty))
        End Get
        Set(newValue As String)
            SetValue(LabelProperty, newValue)
        End Set
    End Property

    Public Property Description As String
        Get
            Return CStr(GetValue(DescriptionProperty))
        End Get
        Set(newValue As String)
            SetValue(DescriptionProperty, newValue)
        End Set
    End Property

    Public Property ControlWidth As Double
        Get
            Return CDbl(GetValue(ControlWidthProperty))
        End Get
        Set(newValue As Double)
            SetValue(ControlWidthProperty, newValue)
        End Set
    End Property

End Class
