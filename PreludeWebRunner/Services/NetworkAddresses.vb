' =====================================================================
'  NetworkAddresses.vb
'  ---------------------------------------------------------------------
'  Helpers for the Broadcast feature:
'    * FindLocalAddresses  - this PC's addresses on the local network
'                            (what other devices type in to reach it)
'    * GeneratePassword    - a random password that's easy to read and
'                            type on another device
' =====================================================================

Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Security.Cryptography
Imports System.Text

''' <summary>One way other devices can reach this PC.</summary>
Public Class LocalNetworkAddress
    ''' <summary>The network adapter's name, e.g. "Wi-Fi" or "Ethernet".</summary>
    Public Property AdapterName As String
    ''' <summary>The IPv4 address, e.g. "192.168.1.23".</summary>
    Public Property Address As String
    ''' <summary>True if the adapter has a router (gateway) - the address other devices on the network will use.</summary>
    Public Property HasGateway As Boolean
End Class

Public NotInheritable Class NetworkAddresses

    ' Shared-only helper; never instantiated.
    Private Sub New()
    End Sub

    ''' <summary>First number of "link-local" addresses Windows invents when no network gives it one (169.254.x.x).</summary>
    Private Const LinkLocalFirstOctet As Byte = 169
    Private Const LinkLocalSecondOctet As Byte = 254

    ''' <summary>
    ''' Password characters: letters and digits only, leaving out ones that are easy to confuse when
    ''' reading from one screen and typing on another (0/O, 1/l/I).
    ''' </summary>
    Private Const PasswordAlphabet As String = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789"
    Public Const GeneratedPasswordLength As Integer = 20

    ''' <summary>
    ''' This PC's IPv4 addresses on working network adapters (Wi-Fi, Ethernet...), best first:
    ''' adapters with a router come before others (e.g. virtual adapters for VMs or WSL).
    ''' </summary>
    Public Shared Function FindLocalAddresses() As List(Of LocalNetworkAddress)
        Dim found As New List(Of LocalNetworkAddress)()

        For Each adapter In NetworkInterface.GetAllNetworkInterfaces()
            If adapter.OperationalStatus <> OperationalStatus.Up Then Continue For
            If adapter.NetworkInterfaceType = NetworkInterfaceType.Loopback OrElse
               adapter.NetworkInterfaceType = NetworkInterfaceType.Tunnel Then Continue For

            Dim properties = adapter.GetIPProperties()
            Dim hasGateway = properties.GatewayAddresses.Any(Function(gateway) gateway.Address.AddressFamily = AddressFamily.InterNetwork AndAlso
                                                                                Not gateway.Address.Equals(Net.IPAddress.Any))

            For Each unicast In properties.UnicastAddresses
                If unicast.Address.AddressFamily <> AddressFamily.InterNetwork Then Continue For
                Dim octets = unicast.Address.GetAddressBytes()
                If octets(0) = LinkLocalFirstOctet AndAlso octets(1) = LinkLocalSecondOctet Then Continue For

                found.Add(New LocalNetworkAddress With {
                    .AdapterName = adapter.Name,
                    .Address = unicast.Address.ToString(),
                    .HasGateway = hasGateway
                })
            Next
        Next

        Return found.OrderByDescending(Function(address) address.HasGateway).ToList()
    End Function

    ''' <summary>Creates a random password from PasswordAlphabet using Windows' secure random generator.</summary>
    Public Shared Function GeneratePassword() As String
        Dim password As New StringBuilder(GeneratedPasswordLength)
        Dim randomByte(0) As Byte
        ' Largest multiple of the alphabet size that fits in a byte: values above it are skipped,
        ' so every character is equally likely.
        Dim acceptableLimit = (256 \ PasswordAlphabet.Length) * PasswordAlphabet.Length

        Using generator As New RNGCryptoServiceProvider()
            While password.Length < GeneratedPasswordLength
                generator.GetBytes(randomByte)
                If randomByte(0) >= acceptableLimit Then Continue While
                password.Append(PasswordAlphabet(randomByte(0) Mod PasswordAlphabet.Length))
            End While
        End Using

        Return password.ToString()
    End Function

End Class
