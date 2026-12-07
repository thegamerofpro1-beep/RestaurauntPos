Option Strict On
Imports System
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OnlineClient
        Implements IDisposable
        Private ReadOnly http As HttpClient
        Public ReadOnly Origin As String
        Public Sub New(address As String, key As String)
            If Not ProductEdition.SupportsOnlineOrdering Then Throw New InvalidOperationException("Online ordering is unavailable in the Standard edition.")
            Dim uri = RestaurantPOS14.Security.ExternalResourceGuard.RequireHttpUri(address, True)
            If uri.AbsolutePath <> "/" OrElse Not String.IsNullOrEmpty(uri.Query) OrElse Not String.IsNullOrEmpty(uri.UserInfo) Then Throw New ArgumentException("Enter the website address without a path, query or embedded credentials.")
            If String.IsNullOrWhiteSpace(key) OrElse Not Regex.IsMatch(key, "^[A-Za-z0-9_-]{32,256}$") Then Throw New ArgumentException("Enter the website's POS connection key.")
            Origin = uri.GetLeftPart(UriPartial.Authority)
            http = New HttpClient(OrderingHttp.Handler()) With {.BaseAddress = New Uri(Origin & "/"), .Timeout = TimeSpan.FromSeconds(20), .MaxResponseContentBufferSize = 4000000}
            http.DefaultRequestHeaders.Authorization = New AuthenticationHeaderValue("Bearer", key)
            http.DefaultRequestHeaders.Add("ngrok-skip-browser-warning", "true")
        End Sub
        Public Async Function Send(path As String, data As JObject, Optional method As String = "POST") As Task(Of JObject)
            If Not path.StartsWith("api/pos/", StringComparison.Ordinal) OrElse path.Contains("..") Then Throw New ArgumentException("Invalid online service operation.")
            Using request As New HttpRequestMessage(New HttpMethod(method), path)
                If data IsNot Nothing Then request.Content = New StringContent(data.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json")
                Using response = Await http.SendAsync(request).ConfigureAwait(False)
                    Dim body = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                    If body.Length > 4000000 Then Throw New InvalidOperationException("The online service response is too large.")
                    If Not response.IsSuccessStatusCode Then Throw New InvalidOperationException("The ordering website returned " & CInt(response.StatusCode).ToString() & ". Check the connection, key and website status.")
                    Return JObject.Parse(body)
                End Using
            End Using
        End Function
        Public Async Function UploadImage(hash As String, bytes As Byte(), Optional contentType As String = "image/jpeg") As Task(Of JObject)
            If String.IsNullOrWhiteSpace(hash) OrElse Not Regex.IsMatch(hash, "^[a-f0-9]{64}$") Then Throw New ArgumentException("Invalid image digest.")
            If bytes Is Nothing OrElse bytes.Length = 0 OrElse bytes.Length > 512000 Then Throw New ArgumentException("Invalid image size.")
            Using request As New HttpRequestMessage(HttpMethod.Put, "api/pos/images/" & hash)
                Dim content As New ByteArrayContent(bytes)
                content.Headers.ContentType = New MediaTypeHeaderValue(contentType)
                request.Content = content
                Using response = Await http.SendAsync(request).ConfigureAwait(False)
                    Dim body = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                    If Not response.IsSuccessStatusCode Then Throw New InvalidOperationException("The ordering website rejected an image upload (" & CInt(response.StatusCode).ToString() & ").")
                    Return JObject.Parse(body)
                End Using
            End Using
        End Function
        Public Sub Dispose() Implements IDisposable.Dispose
            http.Dispose()
        End Sub
    End Class
End Namespace
