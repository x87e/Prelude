' =====================================================================
'  WindowBackdrop.vb
'  ---------------------------------------------------------------------
'  Prelude's window background is always SOLID: the theme's
'  FallbackWindowBackgroundBrush, set on the Window in MainWindow.xaml.
'  There is no Mica, acrylic, blur or transparency of any kind, so the
'  window is drawn the standard WPF way on every Windows 10 and 11 PC,
'  whatever its graphics hardware.
'
'  The only thing done here is on Windows 11: two documented DWM
'  settings that make the window look native there -
'    * the standard rounded corners (Prelude draws its own title bar, so
'      Windows has to be asked for them);
'    * a dark or light window border to match the theme.
'  On Windows 10 nothing is changed at all (MainWindow draws a 1-pixel
'  outline itself instead).
'
'  Must be called after the window handle exists (SourceInitialized) and
'  again after a theme change (for the border colour).
' =====================================================================

Imports System.Runtime.InteropServices
Imports System.Windows.Interop

Friend NotInheritable Class WindowBackdrop

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

#Region "Windows build numbers"

    ''' <summary>Windows 10 and 11 both report major version 10.</summary>
    Private Const Windows10Or11MajorVersion As Integer = 10
    ''' <summary>First Windows 11 build (21H2).</summary>
    Private Const FirstWindows11Build As Integer = 22000

#End Region

    ''' <summary>
    ''' Returns True when running on Windows 11 (which draws its own rounded corners and border).
    ''' </summary>
    Friend Shared Function IsWindows11() As Boolean
        Dim version = GetWindowsVersion()
        Return version.MajorVersion > Windows10Or11MajorVersion OrElse
               (version.MajorVersion = Windows10Or11MajorVersion AndAlso version.BuildNumber >= FirstWindows11Build)
    End Function

    ''' <summary>
    ''' Windows 11 only: asks for rounded corners and a border matching a dark or light theme.
    ''' Does nothing on Windows 10, or if the window has no handle yet. Failures are ignored - the
    ''' window simply keeps Windows' default corners / border.
    ''' </summary>
    ''' <param name="targetWindow">The window to style (its handle must already exist).</param>
    ''' <param name="useDarkMode">True for dark themes, False for light ones.</param>
    Friend Shared Sub ApplyWindows11Frame(targetWindow As Window, useDarkMode As Boolean)
        If Not IsWindows11() Then Return

        ' The Win32 handle (HWND) behind the WPF window.
        Dim windowHandle = New WindowInteropHelper(targetWindow).Handle
        If windowHandle = IntPtr.Zero Then Return

        SetDwmIntegerAttribute(windowHandle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE,
                               If(useDarkMode, NativeMethods.DWM_ATTRIBUTE_ENABLED, NativeMethods.DWM_ATTRIBUTE_DISABLED))
        SetDwmIntegerAttribute(windowHandle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, NativeMethods.DWMWCP_ROUND)
    End Sub

#Region "Private helpers"

    ''' <summary>Sets an integer DWM attribute. Returns True on success.</summary>
    Private Shared Function SetDwmIntegerAttribute(windowHandle As IntPtr, attribute As Integer, value As Integer) As Boolean
        Dim attributeValue = value
        Dim result = NativeMethods.DwmSetWindowAttribute(windowHandle, attribute, attributeValue, Marshal.SizeOf(GetType(Integer)))
        Return result = NativeMethods.S_OK
    End Function

    ''' <summary>Reads the real Windows version (major + build) via RtlGetVersion.</summary>
    Private Shared Function GetWindowsVersion() As NativeMethods.OsVersionInfoEx
        Dim info As New NativeMethods.OsVersionInfoEx()
        info.Size = Marshal.SizeOf(GetType(NativeMethods.OsVersionInfoEx))
        Dim result = NativeMethods.RtlGetVersion(info)
        If result <> NativeMethods.S_OK Then
            ' Extremely unlikely; fall back to .NET's view (accurate here thanks to app.manifest).
            info.MajorVersion = Environment.OSVersion.Version.Major
            info.BuildNumber = Environment.OSVersion.Version.Build
        End If
        Return info
    End Function

#End Region

End Class
