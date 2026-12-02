' =====================================================================
'  ModelEntry.vb
'  ---------------------------------------------------------------------
'  One model file found in the models folder, as listed in the model
'  dropdown.
' =====================================================================

Public Class ModelEntry

    ''' <summary>
    ''' Name shown in the dropdown. Built by MainWindow from FileBaseName or FriendlyName (and the size)
    ''' according to the Model list options on the Application page.
    ''' </summary>
    Public Property DisplayName As String

    ''' <summary>The file name without ".gguf" (and without "-00001-of-0000N" for split models), exactly as on disk.</summary>
    Public Property FileBaseName As String = String.Empty

    ''' <summary>The tidied name, e.g. "Deepseek Coder Lite v2 Q4_K_M" (see ModelCatalog.MakeFriendlyName).</summary>
    Public Property FriendlyName As String = String.Empty

    ''' <summary>Full path to the .gguf file (passed to llama-server with -m).</summary>
    Public Property FullPath As String

    ''' <summary>File size in bytes (shown in the tooltip).</summary>
    Public Property SizeBytes As Long

    ''' <summary>
    ''' Every vision projector ("mmproj...gguf") file in the same folder as the model, sorted by name.
    ''' Empty when there are none. Which one is loaded is decided by ModelCatalog.ChooseVisionProjector.
    ''' </summary>
    Public Property VisionProjectorPaths As New List(Of String)()

    ''' <summary>True when at least one vision file sits next to the model (shows the eye tag in the dropdown list).</summary>
    Public ReadOnly Property HasVisionProjector As Boolean
        Get
            Return VisionProjectorPaths IsNot Nothing AndAlso VisionProjectorPaths.Count > 0
        End Get
    End Property

    ''' <summary>True for the "no models found" placeholder entry.</summary>
    Public Property IsPlaceholder As Boolean

    ''' <summary>The dropdown shows whatever ToString returns.</summary>
    Public Overrides Function ToString() As String
        Return DisplayName
    End Function

End Class
