' =====================================================================
'  SleepBlocker.vb
'  ---------------------------------------------------------------------
'  Asks Windows not to go to sleep while a model is loaded ("Keep this PC
'  awake" on the Application page). The screen may still turn off - only
'  sleep is prevented, so a long reply or a Broadcast session isn't cut
'  off half-way.
'
'  Windows ties this request to the thread that made it, so Prevent and
'  Allow must both be called from the UI thread (they are - from
'  MainWindow). The request also ends automatically when Prelude ends.
' =====================================================================

Public NotInheritable Class SleepBlocker

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>True while sleep is being prevented.</summary>
    Public Shared ReadOnly Property IsPreventingSleep As Boolean
        Get
            Return isActive
        End Get
    End Property

    Private Shared isActive As Boolean

    ''' <summary>Stops Windows sleeping until Allow is called. Safe to call repeatedly.</summary>
    Public Shared Sub Prevent()
        If isActive Then Return
        Dim previousState = NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS Or NativeMethods.ES_SYSTEM_REQUIRED)
        ' 0 means Windows refused; leave isActive False so a later call can try again.
        isActive = (previousState <> 0UI)
    End Sub

    ''' <summary>Lets Windows sleep normally again. Safe to call when not preventing sleep.</summary>
    Public Shared Sub Allow()
        If Not isActive Then Return
        ' ES_CONTINUOUS on its own clears the earlier request.
        NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS)
        isActive = False
    End Sub

End Class
