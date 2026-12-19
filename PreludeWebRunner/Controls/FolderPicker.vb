' =====================================================================
'  FolderPicker.vb
'  ---------------------------------------------------------------------
'  Shows the modern Windows "Select Folder" dialog (the same one File
'  Explorer uses). .NET Framework's WinForms FolderBrowserDialog is the old
'  tree-view style, so this talks to the Windows dialog directly through
'  its COM interface (IFileOpenDialog with the "pick folders" option).
'
'  Usage:
'      Dim chosen = FolderPicker.PickFolder(Me, "Choose your models folder", startFolder)
'      If chosen IsNot Nothing Then ...
' =====================================================================

Imports System.Runtime.InteropServices
Imports System.Windows.Interop

Public NotInheritable Class FolderPicker

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

#Region "Windows constants"

    ''' <summary>Class ID of Windows' standard File Open dialog.</summary>
    Private Shared ReadOnly FileOpenDialogClassId As New Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")
    ''' <summary>Interface ID of IShellItem (needed when creating one from a path).</summary>
    Private Shared ReadOnly ShellItemInterfaceId As New Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")

    ''' <summary>Dialog option: choose folders instead of files.</summary>
    Private Const FOS_PICKFOLDERS As UInteger = &H20UI
    ''' <summary>Dialog option: only allow real file-system locations (not "This PC", libraries, etc.).</summary>
    Private Const FOS_FORCEFILESYSTEM As UInteger = &H40UI
    ''' <summary>Ask a shell item for its normal file-system path.</summary>
    Private Const SIGDN_FILESYSPATH As UInteger = &H80058000UI
    ''' <summary>Result code returned by Show() when the user presses Cancel.</summary>
    Private Const HRESULT_CANCELLED As Integer = &H800704C7
    Private Const S_OK As Integer = 0

#End Region

#Region "Public API"

    ''' <summary>
    ''' Shows the folder dialog. Returns the chosen folder's full path, or Nothing if cancelled.
    ''' </summary>
    ''' <param name="owner">Window the dialog belongs to (it stays on top of this window).</param>
    ''' <param name="title">Text in the dialog's title bar.</param>
    ''' <param name="initialFolder">Folder to open in (ignored if empty or missing).</param>
    Public Shared Function PickFolder(owner As Window, title As String, initialFolder As String) As String
        Dim dialogType = Type.GetTypeFromCLSID(FileOpenDialogClassId)
        If dialogType Is Nothing Then Return Nothing

        Dim dialogObject As Object = Nothing
        Dim startItem As IShellItem = Nothing
        Dim chosenItem As IShellItem = Nothing
        Try
            dialogObject = Activator.CreateInstance(dialogType)
            Dim dialog = DirectCast(dialogObject, IFileOpenDialog)

            ' Folder mode + real folders only (keep any options Windows set by default).
            Dim currentOptions As UInteger
            dialog.GetOptions(currentOptions)
            dialog.SetOptions(currentOptions Or FOS_PICKFOLDERS Or FOS_FORCEFILESYSTEM)
            dialog.SetTitle(title)

            ' Start in the given folder if it exists.
            If Not String.IsNullOrWhiteSpace(initialFolder) AndAlso IO.Directory.Exists(initialFolder) Then
                Dim interfaceId = ShellItemInterfaceId
                If SHCreateItemFromParsingName(initialFolder, IntPtr.Zero, interfaceId, startItem) = S_OK AndAlso startItem IsNot Nothing Then
                    dialog.SetFolder(startItem)
                End If
            End If

            ' Show it, owned by our window so it stays on top.
            Dim ownerHandle = If(owner IsNot Nothing AndAlso owner.IsVisible, New WindowInteropHelper(owner).Handle, IntPtr.Zero)
            Dim showResult = dialog.Show(ownerHandle)
            If showResult = HRESULT_CANCELLED OrElse showResult <> S_OK Then Return Nothing

            ' Read back the chosen folder's path.
            dialog.GetResult(chosenItem)
            If chosenItem Is Nothing Then Return Nothing
            Dim chosenPath As String = Nothing
            chosenItem.GetDisplayName(SIGDN_FILESYSPATH, chosenPath)
            Return chosenPath
        Catch ex As COMException
            Return Nothing
        Finally
            ' Release the COM objects straight away rather than waiting for garbage collection.
            If chosenItem IsNot Nothing Then Marshal.ReleaseComObject(chosenItem)
            If startItem IsNot Nothing Then Marshal.ReleaseComObject(startItem)
            If dialogObject IsNot Nothing Then Marshal.ReleaseComObject(dialogObject)
        End Try
    End Function

#End Region

#Region "COM declarations (method order must match Windows' definitions exactly)"

    ''' <summary>Creates a shell item (Windows' representation of a file/folder) from a path.</summary>
    <DllImport("shell32.dll", CharSet:=CharSet.Unicode, PreserveSig:=True)>
    Private Shared Function SHCreateItemFromParsingName(<MarshalAs(UnmanagedType.LPWStr)> path As String,
                                                        bindContext As IntPtr,
                                                        ByRef interfaceId As Guid,
                                                        <MarshalAs(UnmanagedType.Interface)> ByRef item As IShellItem) As Integer
    End Function

    ''' <summary>Windows' File Open dialog interface (IFileOpenDialog : IFileDialog : IModalWindow).</summary>
    <ComImport, Guid("D57C7288-D4AD-4768-BE02-9D969532D960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IFileOpenDialog
        ' --- IModalWindow ---
        <PreserveSig> Function Show(ownerWindow As IntPtr) As Integer
        ' --- IFileDialog ---
        Sub SetFileTypes(fileTypeCount As UInteger, fileTypes As IntPtr)
        Sub SetFileTypeIndex(fileTypeIndex As UInteger)
        Sub GetFileTypeIndex(ByRef fileTypeIndex As UInteger)
        Sub Advise(eventSink As IntPtr, ByRef cookie As UInteger)
        Sub Unadvise(cookie As UInteger)
        Sub SetOptions(options As UInteger)
        Sub GetOptions(ByRef options As UInteger)
        Sub SetDefaultFolder(item As IShellItem)
        Sub SetFolder(item As IShellItem)
        Sub GetFolder(ByRef item As IShellItem)
        Sub GetCurrentSelection(ByRef item As IShellItem)
        Sub SetFileName(<MarshalAs(UnmanagedType.LPWStr)> fileName As String)
        Sub GetFileName(<MarshalAs(UnmanagedType.LPWStr)> ByRef fileName As String)
        Sub SetTitle(<MarshalAs(UnmanagedType.LPWStr)> title As String)
        Sub SetOkButtonLabel(<MarshalAs(UnmanagedType.LPWStr)> label As String)
        Sub SetFileNameLabel(<MarshalAs(UnmanagedType.LPWStr)> label As String)
        Sub GetResult(ByRef item As IShellItem)
        Sub AddPlace(item As IShellItem, placement As Integer)
        Sub SetDefaultExtension(<MarshalAs(UnmanagedType.LPWStr)> extension As String)
        Sub Close(resultCode As Integer)
        Sub SetClientGuid(ByRef clientId As Guid)
        Sub ClearClientData()
        Sub SetFilter(filter As IntPtr)
        ' --- IFileOpenDialog ---
        Sub GetResults(ByRef items As IntPtr)
        Sub GetSelectedItems(ByRef items As IntPtr)
    End Interface

    ''' <summary>Windows' representation of a file or folder.</summary>
    <ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Friend Interface IShellItem
        Sub BindToHandler(bindContext As IntPtr, ByRef handlerId As Guid, ByRef interfaceId As Guid, ByRef result As IntPtr)
        Sub GetParent(ByRef parent As IShellItem)
        Sub GetDisplayName(nameType As UInteger, <MarshalAs(UnmanagedType.LPWStr)> ByRef name As String)
        Sub GetAttributes(mask As UInteger, ByRef attributes As UInteger)
        Sub Compare(other As IShellItem, hint As UInteger, ByRef order As Integer)
    End Interface

#End Region

End Class
