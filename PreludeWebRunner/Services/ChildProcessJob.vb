' =====================================================================
'  ChildProcessJob.vb
'  ---------------------------------------------------------------------
'  Makes sure llama-server (and anything it starts, such as Prelude's web
'  tool server) can never keep running after Prelude itself has ended -
'  whether Prelude was closed normally, crashed, or was ended from Task
'  Manager.
'
'  How: every llama-server process is put into one Windows "job object"
'  created with the "kill on job close" limit. Only Prelude holds a handle
'  to that job, and Windows closes every handle a program owns when the
'  program ends, however it ends. When the handle closes, Windows ends
'  every process in the job. Child processes started by llama-server join
'  the job automatically.
'
'  The job handle is deliberately never closed by Prelude itself - doing
'  so would end the running model straight away.
' =====================================================================

Imports System.Runtime.InteropServices

Public NotInheritable Class ChildProcessJob

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>The one job object for this run of Prelude (IntPtr.Zero until first needed, or if creation failed).</summary>
    Private Shared jobHandle As IntPtr = IntPtr.Zero

    ''' <summary>Guards creation so two processes started at once can't create two jobs.</summary>
    Private Shared ReadOnly creationLock As New Object()

    ''' <summary>
    ''' Puts a just-started process into the job. Returns True on success. On failure the process still
    ''' runs normally; Prelude's other safety nets (stopping on exit / crash) still apply.
    ''' </summary>
    Public Shared Function TryAddProcess(childProcess As Process) As Boolean
        If childProcess Is Nothing Then Return False
        Dim job = GetOrCreateJob()
        If job = IntPtr.Zero Then Return False

        Try
            Return NativeMethods.AssignProcessToJobObject(job, childProcess.Handle)
        Catch ex As InvalidOperationException
            ' The process has already ended - nothing to guard.
            Return False
        End Try
    End Function

    ''' <summary>Creates the kill-on-close job the first time it is needed.</summary>
    Private Shared Function GetOrCreateJob() As IntPtr
        SyncLock creationLock
            If jobHandle <> IntPtr.Zero Then Return jobHandle

            Dim newJob = NativeMethods.CreateJobObject(IntPtr.Zero, Nothing)
            If newJob = IntPtr.Zero Then Return IntPtr.Zero

            ' Ask Windows to end every process in the job when the last handle to it closes.
            Dim limits As New NativeMethods.JobObjectExtendedLimitInformation()
            limits.BasicLimitInformation.LimitFlags = NativeMethods.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            Dim limitsSize = Marshal.SizeOf(GetType(NativeMethods.JobObjectExtendedLimitInformation))

            If Not NativeMethods.SetInformationJobObject(newJob, NativeMethods.JobObjectExtendedLimitInformationClass,
                                                         limits, limitsSize) Then
                ' Without the limit the job would be useless; close the handle and don't use it.
                NativeMethods.CloseHandle(newJob)
                Return IntPtr.Zero
            End If

            jobHandle = newJob
            Return jobHandle
        End SyncLock
    End Function

End Class
