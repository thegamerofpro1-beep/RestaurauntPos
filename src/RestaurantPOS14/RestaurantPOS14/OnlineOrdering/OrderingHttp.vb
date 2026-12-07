Option Strict On
Imports System.Net
Imports System.Net.Http
Imports System.Security.Authentication

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OrderingHttp
        Public Shared Function Handler() As HttpClientHandler
            ' The recovered executable has legacy CLR compatibility settings.
            ' Pin these HTTPS clients to TLS 1.2 without changing SQL or global
            ' protocol settings; certificate/name verification remains enabled.
            Return New HttpClientHandler With {.AllowAutoRedirect = False, .SslProtocols = SslProtocols.Tls12}
        End Function
    End Class
End Namespace
