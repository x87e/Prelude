' =====================================================================
'  NativeMethods.vb
'  ---------------------------------------------------------------------
'  Declarations for the Windows API functions the UI needs that WPF
'  doesn't expose itself:
'    * DWM (Desktop Window Manager)  : Windows 11 rounded corners and border colour
'    * Window styles                 : hiding Windows' own caption buttons / true maximise
'    * Monitor info                  : keeping the expanded window on-screen
'    * RtlGetVersion                 : reliable Windows build number
'    * Job objects                   : llama-server is closed automatically if Prelude ends for any reason
'    * SetThreadExecutionState       : keep the PC awake while a model is loaded
'
'  "<DllImport(...)>" tells .NET which system DLL contains the function;
'  the empty Function body is normal - the real code lives in Windows.
' =====================================================================

Imports System.Runtime.InteropServices

Friend NotInheritable Class NativeMethods

    ' Private constructor: this class only holds Shared declarations and is never instantiated.
    Private Sub New()
    End Sub

#Region "DWM window attributes (Windows 11 border colour and corners)"

    ' Attribute IDs passed to DwmSetWindowAttribute.
    ''' <summary>Tell DWM the window is dark-themed (Windows 11 then draws a dark window border).</summary>
    Friend Const DWMWA_USE_IMMERSIVE_DARK_MODE As Integer = 20
    ''' <summary>Windows 11: corner rounding preference.</summary>
    Friend Const DWMWA_WINDOW_CORNER_PREFERENCE As Integer = 33
    ' Values for DWMWA_WINDOW_CORNER_PREFERENCE.
    ''' <summary>Standard Windows 11 rounded corners.</summary>
    Friend Const DWMWCP_ROUND As Integer = 2

    ' Simple on/off values used by boolean-style attributes.
    Friend Const DWM_ATTRIBUTE_ENABLED As Integer = 1
    Friend Const DWM_ATTRIBUTE_DISABLED As Integer = 0

    ''' <summary>Sets a DWM attribute on a window. Returns 0 (S_OK) on success.</summary>
    <DllImport("dwmapi.dll")>
    Friend Shared Function DwmSetWindowAttribute(windowHandle As IntPtr,
                                                 attribute As Integer,
                                                 ByRef attributeValue As Integer,
                                                 attributeSize As Integer) As Integer
    End Function

    ''' <summary>Result code meaning "succeeded" for COM/DWM style functions.</summary>
    Friend Const S_OK As Integer = 0

#End Region

#Region "Window styles (hiding the native caption buttons)"

    ''' <summary>Index for reading/writing a window's basic style bits.</summary>
    Friend Const GWL_STYLE As Integer = -16
    ''' <summary>Style bit for the system menu. Removing it makes sure Windows never draws its own
    ''' min/max/close buttons underneath ours.</summary>
    Friend Const WS_SYSMENU As Integer = &H80000
    ''' <summary>Style bit that allows a true maximise. Removed because the window's height is fixed
    ''' (compact or expanded); our own maximise button stretches to full screen width instead.
    ''' Removing it also stops double-click-title / drag-to-top from maximising.</summary>
    Friend Const WS_MAXIMIZEBOX As Integer = &H10000

    <DllImport("user32.dll", SetLastError:=True)>
    Friend Shared Function GetWindowLong(windowHandle As IntPtr, index As Integer) As Integer
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Friend Shared Function SetWindowLong(windowHandle As IntPtr, index As Integer, newValue As Integer) As Integer
    End Function

#End Region

#Region "Moving / resizing the window in a single step"

    ''' <summary>SetWindowPos flag: keep the window's place in the front-to-back order.</summary>
    Friend Const SWP_NOZORDER As Integer = &H4
    ''' <summary>SetWindowPos flag: don't steal focus / activate the window.</summary>
    Friend Const SWP_NOACTIVATE As Integer = &H10

    ''' <summary>Gets the window's outer rectangle in physical screen pixels.</summary>
    <DllImport("user32.dll")>
    Friend Shared Function GetWindowRect(windowHandle As IntPtr, ByRef bounds As NativeRect) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ''' <summary>Moves and resizes a window in one operation (physical pixels), so a move plus a
    ''' resize can't appear on screen as two separate jumps.</summary>
    <DllImport("user32.dll", SetLastError:=True)>
    Friend Shared Function SetWindowPos(windowHandle As IntPtr, insertAfter As IntPtr,
                                        x As Integer, y As Integer, width As Integer, height As Integer,
                                        flags As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

#End Region

#Region "Monitor work area (keeping the expanded window on-screen)"

    ''' <summary>If the window isn't clearly on one monitor, use the closest one.</summary>
    Friend Const MONITOR_DEFAULTTONEAREST As Integer = 2

    ''' <summary>Rectangle in physical pixels.</summary>
    <StructLayout(LayoutKind.Sequential)>
    Friend Structure NativeRect
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    ''' <summary>Monitor bounds. WorkArea excludes the taskbar.</summary>
    <StructLayout(LayoutKind.Sequential)>
    Friend Structure MonitorInfo
        Public Size As Integer
        Public MonitorArea As NativeRect
        Public WorkArea As NativeRect
        Public Flags As Integer
    End Structure

    <DllImport("user32.dll")>
    Friend Shared Function MonitorFromWindow(windowHandle As IntPtr, flags As Integer) As IntPtr
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Friend Shared Function GetMonitorInfo(monitorHandle As IntPtr, ByRef info As MonitorInfo) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

#End Region

#Region "Job objects (close llama-server whenever Prelude ends)"

    ' A "job object" groups processes. With the KILL_ON_JOB_CLOSE limit set, Windows ends every
    ' process in the job as soon as the last handle to the job is closed - and Windows closes all of
    ' a program's handles when it ends, even if it crashes or is ended from Task Manager. So putting
    ' llama-server into a job that only Prelude holds a handle to guarantees it never outlives Prelude.

    ''' <summary>SetInformationJobObject class ID for JobObjectExtendedLimitInformation.</summary>
    Friend Const JobObjectExtendedLimitInformationClass As Integer = 9
    ''' <summary>Limit flag: end every process in the job when the job's last handle closes.</summary>
    Friend Const JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE As Integer = &H2000

    ''' <summary>JOBOBJECT_BASIC_LIMIT_INFORMATION. Field order/types must match Windows exactly
    ''' (UIntPtr = pointer-sized, so the layout is right on both 32- and 64-bit).</summary>
    <StructLayout(LayoutKind.Sequential)>
    Friend Structure JobObjectBasicLimitInformation
        Public PerProcessUserTimeLimit As Long
        Public PerJobUserTimeLimit As Long
        Public LimitFlags As Integer
        Public MinimumWorkingSetSize As UIntPtr
        Public MaximumWorkingSetSize As UIntPtr
        Public ActiveProcessLimit As Integer
        Public Affinity As UIntPtr
        Public PriorityClass As Integer
        Public SchedulingClass As Integer
    End Structure

    ''' <summary>IO_COUNTERS (only here because it is part of the extended structure below).</summary>
    <StructLayout(LayoutKind.Sequential)>
    Friend Structure IoCounters
        Public ReadOperationCount As ULong
        Public WriteOperationCount As ULong
        Public OtherOperationCount As ULong
        Public ReadTransferCount As ULong
        Public WriteTransferCount As ULong
        Public OtherTransferCount As ULong
    End Structure

    ''' <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION.</summary>
    <StructLayout(LayoutKind.Sequential)>
    Friend Structure JobObjectExtendedLimitInformation
        Public BasicLimitInformation As JobObjectBasicLimitInformation
        Public IoInfo As IoCounters
        Public ProcessMemoryLimit As UIntPtr
        Public JobMemoryLimit As UIntPtr
        Public PeakProcessMemoryUsed As UIntPtr
        Public PeakJobMemoryUsed As UIntPtr
    End Structure

    ''' <summary>Creates an (unnamed) job object. Returns IntPtr.Zero on failure.</summary>
    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Friend Shared Function CreateJobObject(securityAttributes As IntPtr, name As String) As IntPtr
    End Function

    ''' <summary>Sets limits on a job object (here: kill-on-close).</summary>
    <DllImport("kernel32.dll", SetLastError:=True)>
    Friend Shared Function SetInformationJobObject(jobHandle As IntPtr, informationClass As Integer,
                                                   ByRef information As JobObjectExtendedLimitInformation,
                                                   informationLength As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ''' <summary>Puts a running process into the job (its future child processes join automatically).</summary>
    <DllImport("kernel32.dll", SetLastError:=True)>
    Friend Shared Function AssignProcessToJobObject(jobHandle As IntPtr, processHandle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ''' <summary>Closes an open Windows handle (job object, directory handle, etc.).</summary>
    <DllImport("kernel32.dll", SetLastError:=True)>
    Friend Shared Function CloseHandle(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

#End Region

#Region "Atomic file replacement and real folder paths"

    ''' <summary>MoveFileEx flag: replace the destination file in one step if it already exists.</summary>
    Friend Const MOVEFILE_REPLACE_EXISTING As Integer = &H1
    ''' <summary>MoveFileEx flag: wait until the rename is flushed on disk before returning.</summary>
    Friend Const MOVEFILE_WRITE_THROUGH As Integer = &H8

    ''' <summary>Renames / replaces a file in a single operation (works on NTFS, FAT32/exFAT and network drives).</summary>
    <DllImport("kernel32.dll", EntryPoint:="MoveFileExW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Friend Shared Function MoveFileEx(existingFileName As String, newFileName As String, flags As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Friend Const FILE_SHARE_ALL As Integer = &H1 Or &H2 Or &H4
    Friend Const OPEN_EXISTING As Integer = 3
    ''' <summary>Required by CreateFile when opening a directory handle (needed to resolve symlinks / junctions).</summary>
    Friend Const FILE_FLAG_BACKUP_SEMANTICS As Integer = &H2000000
    Friend Shared ReadOnly INVALID_HANDLE_VALUE As New IntPtr(-1)

    <DllImport("kernel32.dll", EntryPoint:="CreateFileW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Friend Shared Function CreateFile(fileName As String, desiredAccess As Integer, shareMode As Integer,
                                      securityAttributes As IntPtr, creationDisposition As Integer,
                                      flagsAndAttributes As Integer, templateFile As IntPtr) As IntPtr
    End Function

    ''' <summary>Resolves a file/directory handle to its true target path (following junctions and symbolic links).</summary>
    <DllImport("kernel32.dll", EntryPoint:="GetFinalPathNameByHandleW", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Friend Shared Function GetFinalPathNameByHandle(fileHandle As IntPtr,
                                                    <Out> filePath As Text.StringBuilder,
                                                    filePathCapacity As Integer,
                                                    flags As Integer) As Integer
    End Function

#End Region

#Region "Keeping the PC awake"

    ''' <summary>Flag: the setting stays in force until changed again (not just for one moment).</summary>
    Friend Const ES_CONTINUOUS As UInteger = &H80000000UI
    ''' <summary>Flag: the system must stay awake (the display may still turn off).</summary>
    Friend Const ES_SYSTEM_REQUIRED As UInteger = &H1UI

    ''' <summary>Tells Windows not to sleep while this thread asks it not to. Returns the previous state (0 = failed).</summary>
    <DllImport("kernel32.dll")>
    Friend Shared Function SetThreadExecutionState(flags As UInteger) As UInteger
    End Function

#End Region

#Region "OS version"

    ''' <summary>Windows version details filled in by RtlGetVersion.</summary>
    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Friend Structure OsVersionInfoEx
        Public Size As Integer
        Public MajorVersion As Integer
        Public MinorVersion As Integer
        Public BuildNumber As Integer
        Public PlatformId As Integer
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=128)>
        Public ServicePackText As String
        Public ServicePackMajor As UShort
        Public ServicePackMinor As UShort
        Public SuiteMask As UShort
        Public ProductType As Byte
        Public Reserved As Byte
    End Structure

    ''' <summary>Kernel-level version query. Unlike Environment.OSVersion it always reports the true build.
    ''' Returns 0 on success.</summary>
    <DllImport("ntdll.dll")>
    Friend Shared Function RtlGetVersion(ByRef versionInfo As OsVersionInfoEx) As Integer
    End Function

#End Region

End Class
