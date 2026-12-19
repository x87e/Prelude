' =====================================================================
'  ApplicationOptions.vb
'  ---------------------------------------------------------------------
'  The fixed choices offered by the dropdowns on the Application page.
'
'  Each choice has:
'    Id          - the value saved in app_config.json (never shown, never translated)
'    DisplayName - the text shown in the dropdown
'
'  The dropdowns use DisplayMemberPath="DisplayName" and
'  SelectedValuePath="Id", so code only ever deals with the Ids below.
' =====================================================================

''' <summary>One entry in an Application-page dropdown.</summary>
Public Class SettingChoice

    Public Sub New(choiceId As String, choiceDisplayName As String)
        Id = choiceId
        DisplayName = choiceDisplayName
    End Sub

    ''' <summary>Value saved in app_config.json.</summary>
    Public ReadOnly Property Id As String

    ''' <summary>Text shown in the dropdown.</summary>
    Public ReadOnly Property DisplayName As String

    Public Overrides Function ToString() As String
        Return DisplayName
    End Function

End Class

''' <summary>Every dropdown's choices and their saved Ids.</summary>
Public NotInheritable Class ApplicationOptions

    ' Shared-only holder; never instantiated.
    Private Sub New()
    End Sub

#Region "When the window is closed"

    ''' <summary>Closing the window stops the model and exits Prelude.</summary>
    Public Const CloseExits As String = "exit"
    ''' <summary>Closing the window hides Prelude in the system tray; the model keeps running.</summary>
    Public Const CloseToTray As String = "tray"

    Public Shared ReadOnly CloseBehaviourChoices As New List(Of SettingChoice) From {
        New SettingChoice(CloseExits, "Stop the model and exit"),
        New SettingChoice(CloseToTray, "Keep running in the system tray")
    }

#End Region

#Region "llama-server priority"

    Public Const PriorityBelowNormal As String = "below-normal"
    Public Const PriorityNormal As String = "normal"
    Public Const PriorityAboveNormal As String = "above-normal"

    Public Shared ReadOnly PriorityChoices As New List(Of SettingChoice) From {
        New SettingChoice(PriorityBelowNormal, "Below normal"),
        New SettingChoice(PriorityNormal, "Normal"),
        New SettingChoice(PriorityAboveNormal, "Above normal")
    }

    ''' <summary>Turns a saved priority Id into the Windows process priority.</summary>
    Public Shared Function ToProcessPriority(priorityId As String) As ProcessPriorityClass
        Select Case priorityId
            Case PriorityBelowNormal : Return ProcessPriorityClass.BelowNormal
            Case PriorityAboveNormal : Return ProcessPriorityClass.AboveNormal
            Case Else : Return ProcessPriorityClass.Normal
        End Select
    End Function

#End Region

#Region "When a change needs a restart"

    Public Const RestartAsk As String = "ask"
    Public Const RestartAutomatically As String = "auto"
    Public Const RestartNever As String = "never"

    Public Shared ReadOnly RestartBehaviourChoices As New List(Of SettingChoice) From {
        New SettingChoice(RestartAsk, "Ask me"),
        New SettingChoice(RestartAutomatically, "Restart the model automatically"),
        New SettingChoice(RestartNever, "Don't restart (applies next time)")
    }

#End Region

#Region "Interface size"

    ''' <summary>Normal size (no extra scaling).</summary>
    Public Const DefaultUiScalePercent As Integer = 100

    ''' <summary>Sizes offered, as percentages. The Id is the number as text, e.g. "90".</summary>
    Private Shared ReadOnly UiScalePercents As Integer() = {80, 90, 100, 110, 125, 150}

    Public Shared ReadOnly UiScaleChoices As List(Of SettingChoice) =
        UiScalePercents.Select(Function(percent) New SettingChoice(percent.ToString(Globalization.CultureInfo.InvariantCulture), percent & "%" & If(percent = DefaultUiScalePercent, " (normal)", String.Empty))).ToList()

    ''' <summary>Makes sure a saved size is one of the offered ones (anything else becomes 100%).</summary>
    Public Shared Function NormaliseUiScale(percent As Integer) As Integer
        Return If(UiScalePercents.Contains(percent), percent, DefaultUiScalePercent)
    End Function

#End Region

#Region "Model list order"

    Public Const SortByName As String = "name"
    Public Const SortBySizeSmallestFirst As String = "size-ascending"
    Public Const SortBySizeLargestFirst As String = "size-descending"
    Public Const SortByRecentlyUsed As String = "recent"

    Public Shared ReadOnly ModelSortChoices As New List(Of SettingChoice) From {
        New SettingChoice(SortByName, "Name"),
        New SettingChoice(SortBySizeSmallestFirst, "Size (smallest first)"),
        New SettingChoice(SortBySizeLargestFirst, "Size (largest first)"),
        New SettingChoice(SortByRecentlyUsed, "Recently used")
    }

    ''' <summary>How many recently run models are remembered for "Recently used".</summary>
    Public Const RecentModelsToRemember As Integer = 20

#End Region

#Region "llama.cpp update check"

    Public Const UpdateCheckNever As String = "never"
    Public Const UpdateCheckDaily As String = "daily"
    Public Const UpdateCheckWeekly As String = "weekly"

    Public Shared ReadOnly UpdateCheckChoices As New List(Of SettingChoice) From {
        New SettingChoice(UpdateCheckNever, "Never"),
        New SettingChoice(UpdateCheckDaily, "Once a day"),
        New SettingChoice(UpdateCheckWeekly, "Once a week")
    }

    ''' <summary>Time that must pass between automatic checks for a frequency Id (Nothing = never check).</summary>
    Public Shared Function GetUpdateCheckInterval(frequencyId As String) As TimeSpan?
        Select Case frequencyId
            Case UpdateCheckDaily : Return TimeSpan.FromDays(1)
            Case UpdateCheckWeekly : Return TimeSpan.FromDays(7)
            Case Else : Return Nothing
        End Select
    End Function

#End Region

    ''' <summary>Returns the Id if it is one of the choices, otherwise the fallback Id (protects against hand-edited files).</summary>
    Public Shared Function ValidOrDefault(choices As List(Of SettingChoice), savedId As String, fallbackId As String) As String
        Return If(choices.Any(Function(choice) choice.Id = savedId), savedId, fallbackId)
    End Function

End Class
