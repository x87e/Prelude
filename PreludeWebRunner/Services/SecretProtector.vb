' =====================================================================
'  SecretProtector.vb
'  ---------------------------------------------------------------------
'  Encrypts the Broadcast password and the Brave API key before they are
'  written to app-settings.json, using Windows' built-in Data Protection
'  API (DPAPI, "CurrentUser" scope).
'
'    * Only the same Windows account on the same PC can decrypt them, so
'      copying app-settings.json elsewhere doesn't reveal them.
'    * No password or key file to manage - Windows looks after the key.
'    * Prelude's web tool server (started by llama-server as the same
'      user) can still decrypt the Brave key when it needs it.
'
'  Encrypted text is stored as Base64 so it fits in the JSON file.
' =====================================================================

Imports System.Security.Cryptography
Imports System.Text

Public NotInheritable Class SecretProtector

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>
    ''' Extra fixed bytes mixed into the encryption ("entropy"), so other programs using DPAPI for the
    ''' same Windows account can't simply decrypt Prelude's secrets by accident. Not a password.
    ''' </summary>
    Private Shared ReadOnly PreludeEntropy As Byte() = Encoding.UTF8.GetBytes("Prelude Local Model Runner - settings secrets v1")

    ''' <summary>Encrypts text for this Windows account. Empty in = Nothing out (so nothing is written to the file).</summary>
    Public Shared Function Protect(plainText As String) As String
        If String.IsNullOrEmpty(plainText) Then Return Nothing
        Dim plainBytes = Encoding.UTF8.GetBytes(plainText)
        Dim encryptedBytes = ProtectedData.Protect(plainBytes, PreludeEntropy, DataProtectionScope.CurrentUser)
        Return Convert.ToBase64String(encryptedBytes)
    End Function

    ''' <summary>
    ''' Decrypts text made by Protect. Returns "" if there is nothing to decrypt, or if it can't be
    ''' decrypted (e.g. the settings file was copied from another PC or Windows account).
    ''' </summary>
    Public Shared Function Unprotect(protectedText As String) As String
        If String.IsNullOrEmpty(protectedText) Then Return String.Empty
        Try
            Dim encryptedBytes = Convert.FromBase64String(protectedText)
            Dim plainBytes = ProtectedData.Unprotect(encryptedBytes, PreludeEntropy, DataProtectionScope.CurrentUser)
            Return Encoding.UTF8.GetString(plainBytes)
        Catch ex As FormatException
            Return String.Empty
        Catch ex As CryptographicException
            Return String.Empty
        End Try
    End Function

End Class
