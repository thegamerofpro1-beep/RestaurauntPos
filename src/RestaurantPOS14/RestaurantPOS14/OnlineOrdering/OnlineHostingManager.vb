Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OnlineHostingManager
        Private Shared ReadOnly Gate As New SemaphoreSlim(1, 1)
        Private Shared node As HostedProcess, tunnel As HostedProcess
        Private Shared cycleTimer As System.Threading.Timer
        Private Shared initialized As Integer, closing As Boolean
        Private Shared apiKey As String = "", loopback As String = "", instance As String = ""
        Private Shared runningPort As Integer = 0
        Private Shared localAddresses As String() = {}
        Public Shared Property PublicAddress As String = ""
        Public Shared Property Status As String = "Ordering website stopped"
        Public Shared ReadOnly Property LocalAddress As String
            Get
                Return localAddresses.FirstOrDefault(Function(value) Not value.Contains("127.0.0.1"))
            End Get
        End Property
        Public Shared ReadOnly Property DetectedLocalAddresses As String()
            Get
                Dim lan = localAddresses.Where(Function(value) Not value.Contains("127.0.0.1")).ToArray()
                Return If(lan.Length > 0, lan, localAddresses.ToArray())
            End Get
        End Property
        Public Shared ReadOnly Property LocalAddressesText As String
            Get
                Return String.Join(Environment.NewLine, localAddresses)
            End Get
        End Property
        Public Shared ReadOnly Property IsRunning As Boolean
            Get
                Return node IsNot Nothing AndAlso node.IsRunning
            End Get
        End Property
        Private Shared Function AdapterRank(adapter As NetworkInterface, bytes As Byte()) As Integer
            Dim label = (If(adapter.Name, "") & " " & If(adapter.Description, "")).ToLowerInvariant()
            Dim isVirtual = label.Contains("vethernet") OrElse label.Contains("virtual") OrElse label.Contains("hyper-v") OrElse label.Contains("wsl") OrElse label.Contains("vmware") OrElse label.Contains("virtualbox") OrElse label.Contains("docker") OrElse label.Contains("vpn") OrElse label.Contains("tailscale") OrElse label.Contains("zerotier") OrElse label.Contains("tap-") OrElse label.Contains("wireguard") OrElse label.Contains("bluetooth") OrElse label.Contains("hamachi")
            Dim baseRank As Integer = If(isVirtual, 100, If(adapter.NetworkInterfaceType = NetworkInterfaceType.Wireless80211, 0, If(adapter.NetworkInterfaceType = NetworkInterfaceType.Ethernet, 10, 30)))
            Dim subnetRank As Integer = If(bytes(0) = 192 AndAlso bytes(1) = 168, 0, If(bytes(0) = 10, 1, 2))
            Return baseRank + subnetRank
        End Function
        Public Shared Function PrivateAddresses(port As Integer) As String()
            Dim candidates As New List(Of Tuple(Of Integer, String))()
            For Each adapter In NetworkInterface.GetAllNetworkInterfaces().Where(Function(item) item.OperationalStatus = OperationalStatus.Up AndAlso item.NetworkInterfaceType <> NetworkInterfaceType.Loopback)
                For Each unicast In adapter.GetIPProperties().UnicastAddresses
                    Dim address = unicast.Address
                    If address.AddressFamily <> AddressFamily.InterNetwork Then Continue For
                    Dim bytes = address.GetAddressBytes()
                    If bytes(0) = 10 OrElse (bytes(0) = 192 AndAlso bytes(1) = 168) OrElse (bytes(0) = 172 AndAlso bytes(1) >= 16 AndAlso bytes(1) <= 31) Then
                        candidates.Add(Tuple.Create(AdapterRank(adapter, bytes), "http://" & address.ToString() & ":" & port.ToString()))
                    End If
                Next
            Next
            Dim result As New List(Of String) From {"http://127.0.0.1:" & port.ToString()}
            result.AddRange(candidates.OrderBy(Function(c) c.Item1).Select(Function(c) c.Item2))
            Return result.Distinct().Take(30).ToArray()
        End Function
        Private Shared Function FreeLoopbackPort() As Integer
            Dim listener As New TcpListener(IPAddress.Loopback, 0)
            listener.Start()
            Try
                Return DirectCast(listener.LocalEndpoint, IPEndPoint).Port
            Finally
                listener.Stop()
            End Try
        End Function
        Public Shared Function NgrokAddress(response As JObject, port As Integer) As String
            For Each item As JObject In If(TryCast(response("tunnels"), JArray), New JArray())
                Dim address As Uri = Nothing, upstream As Uri = Nothing
                If Uri.TryCreate(CStr(item("public_url")), UriKind.Absolute, address) AndAlso address.Scheme = "https" AndAlso Uri.TryCreate(CStr(item("config")?("addr")), UriKind.Absolute, upstream) AndAlso upstream.IsLoopback AndAlso upstream.Port = port Then
                    If address.AbsolutePath = "/" AndAlso address.Query = "" AndAlso address.UserInfo = "" AndAlso System.Text.RegularExpressions.Regex.IsMatch(address.Host, "\.(ngrok-free\.app|ngrok-free\.dev|ngrok\.app|ngrok\.dev|ngrok\.io)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) Then Return address.GetLeftPart(UriPartial.Authority)
                End If
            Next
            Return Nothing
        End Function
        Public Shared Function NgrokConfiguration(port As Integer) As String
            If port < 1024 OrElse port > 65535 Then Throw New ArgumentOutOfRangeException(NameOf(port))
            Return "version: 3" & vbLf & "agent:" & vbLf & "  web_addr: 127.0.0.1:" & port.ToString() & vbLf & "  console_ui: false" & vbLf & "  remote_management: false" & vbLf & "  log: stdout" & vbLf & "  log_format: json" & vbLf & "  log_level: warn" & vbLf
        End Function
        Private Shared Function CycleIntervalMs() As Integer
            Dim hosting = SettingsHost.Current.OnlineOrders.Hosting
            Return If(hosting IsNot Nothing AndAlso hosting.AutoSendAndPrintKot, 3000, 15000)
        End Function
        Public Shared Sub RefreshPollInterval()
            If cycleTimer IsNot Nothing AndAlso Not closing Then
                Dim interval = CycleIntervalMs()
                cycleTimer.Change(Math.Min(500, interval), interval)
            End If
        End Sub
        Public Shared Sub InitializeAfterLogin()
            If Not ProductEdition.SupportsOnlineOrdering OrElse Interlocked.Exchange(initialized, 1) <> 0 Then Return
            Task.Run(Async Function()
                         Try
                             Dim settings = SettingsHost.Current.OnlineOrders.Hosting
                             If settings IsNot Nothing AndAlso settings.Enabled AndAlso settings.AutoStart Then Await StartWebsite(settings.PublicEnabled).ConfigureAwait(False)
                         Catch
                             Status = "Website could not restart. Open Advanced Settings > Online ordering."
                         End Try
                     End Function)
        End Sub
        Private Shared Function HostStartInfo(file As String, arguments As String) As ProcessStartInfo
            Dim start As New ProcessStartInfo(file, arguments) With {.WorkingDirectory = OnlineHostingRuntime.RuntimeDirectory}
            ' Do not let credentials inherited from a parent process configure an
            ' unrelated agent/proxy or change the website's private data directory.
            For Each name In New String() {"NODE_OPTIONS", "NGROK_API_KEY", "NGROK_AUTHTOKEN", "PUBLIC_ORIGIN", "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "POS_API_KEY"}
                start.EnvironmentVariables.Remove(name)
            Next
            Return start
        End Function
        Public Shared Async Function StartWebsite(publicInternet As Boolean) As Task
            If Not ProductEdition.SupportsOnlineOrdering Then Throw New InvalidOperationException("Website hosting is available in the Online edition.")
            Await Gate.WaitAsync().ConfigureAwait(False)
            Try
                If closing Then Return
                Dim settings = SettingsHost.Current, hosting = settings.OnlineOrders.Hosting
                If hosting.Port < 1024 OrElse hosting.Port > 65535 Then Throw New InvalidOperationException("Use a local port from 1024 to 65535.")
                If IsRunning AndAlso loopback <> "http://127.0.0.1:" & hosting.Port.ToString() Then Throw New InvalidOperationException("Stop the website before changing its local port.")
                If Not IsRunning Then
                    If Not Environment.Is64BitOperatingSystem Then Throw New InvalidOperationException("Hosting requires 64-bit Windows 10 or 11.")
                    Dim reservation As New TcpListener(IPAddress.Any, hosting.Port)
                    Try
                        reservation.ExclusiveAddressUse = True : reservation.Start()
                    Catch ex As SocketException
                        Throw New InvalidOperationException("The local port is busy or unavailable. Choose another port; no other program was stopped.")
                    Finally
                        reservation.Stop()
                    End Try
                    Dim executable = Path.Combine(OnlineHostingRuntime.RuntimeDirectory, "node.exe"), script = Path.Combine(OnlineHostingRuntime.RuntimeDirectory, "server.mjs")
                    If Not File.Exists(executable) OrElse Not File.Exists(script) Then Throw New InvalidOperationException("The website runtime is missing. Install the latest Online edition setup.")
                    Dim data = Path.Combine(OnlineHostingRuntime.UserDirectory, "data")
                    Directory.CreateDirectory(data)
                    apiKey = settings.OnlineOrders.ApiKey
                    If String.IsNullOrWhiteSpace(apiKey) Then
                        If File.Exists(Path.Combine(data, "orders.sqlite")) Then Throw New InvalidOperationException("The saved website key is missing. Restore this Windows user's protected settings before starting the existing order queue.")
                        Dim bytes(31) As Byte
                        Using random = RandomNumberGenerator.Create()
                            random.GetBytes(bytes)
                        End Using
                        apiKey = Convert.ToBase64String(bytes).TrimEnd("="c).Replace("+", "-").Replace("/", "_")
                        SettingsHost.SecretStore.SetSecret(settings.OnlineOrders.ApiKeySecretKey, apiKey)
                    End If
                    localAddresses = PrivateAddresses(hosting.Port)
                    runningPort = hosting.Port
                    loopback = "http://127.0.0.1:" & hosting.Port.ToString() : instance = Guid.NewGuid().ToString("N")
                    Dim start = HostStartInfo(executable, """" & script & """")
                    start.EnvironmentVariables("POS_API_KEY") = apiKey
                    start.EnvironmentVariables("DATA_DIR") = data
                    start.EnvironmentVariables("HOST") = "0.0.0.0" : start.EnvironmentVariables("PORT") = hosting.Port.ToString()
                    start.EnvironmentVariables("NODE_ENV") = "production" : start.EnvironmentVariables("MANAGED_HOSTING") = "1"
                    start.EnvironmentVariables("TRUST_PROXY") = "0"
                    start.EnvironmentVariables("LOCAL_ORIGINS") = JsonConvert.SerializeObject(localAddresses)
                    start.EnvironmentVariables("RPOS_HOST_INSTANCE") = instance
                    Status = "Starting the local ordering website…"
                    If node IsNot Nothing Then node.Dispose()
                    node = New HostedProcess(start)
                    Dim ready As Boolean = False
                    Using client As New OnlineClient(loopback, apiKey)
                        For attempt As Integer = 1 To 30
                            If Not node.IsRunning OrElse closing Then Exit For
                            Try
                                Dim response = Await client.Send("api/pos/hosting", Nothing, "GET").ConfigureAwait(False)
                                If CStr(response("instanceId")) <> instance Then Throw New InvalidOperationException("The local port is used by another application. Stop this website and choose a different port.")
                                ready = True : Exit For
                            Catch ex As HttpRequestException
                            End Try
                            Await Task.Delay(300).ConfigureAwait(False)
                        Next
                    End Using
                    If Not ready Then
                        node.Dispose() : node = Nothing
                        Throw New InvalidOperationException("The ordering website could not start. Its local port may be busy. Choose another port; no other program was stopped.")
                    End If
                    OnlineSettingsWriter.Save(New JObject From {{"OnlineOrders", New JObject From {{"BaseUrl", loopback}, {"Hosting", New JObject From {{"Enabled", True}, {"PublicEnabled", False}}}}}, {"Features", New JObject From {{"OnlineOrders", True}}}})
                    OnlineOrderSync.Invalidate()
                    If cycleTimer Is Nothing Then cycleTimer = New System.Threading.Timer(Sub() Cycle(), Nothing, 1000, CycleIntervalMs()) Else RefreshPollInterval()
                End If
                If Not publicInternet Then
                    If tunnel IsNot Nothing Then tunnel.Dispose() : tunnel = Nothing
                    PublicAddress = ""
                    Using client As New OnlineClient(loopback, apiKey)
                        Await client.Send("api/pos/hosting", New JObject From {{"publicOrigin", ""}}, "PUT").ConfigureAwait(False)
                    End Using
                    OnlineSettingsWriter.Save(New JObject From {{"OnlineOrders", New JObject From {{"Hosting", New JObject From {{"PublicEnabled", False}}}}}})
                End If
                If publicInternet AndAlso (tunnel Is Nothing OrElse Not tunnel.IsRunning) Then
                    Dim token = SettingsHost.Current.OnlineOrders.Hosting.NgrokToken
                    If String.IsNullOrWhiteSpace(token) Then Throw New InvalidOperationException("Sign in to ngrok and paste your account's authtoken in Advanced Settings. Email alone cannot authenticate ngrok.")
                    Status = "Preparing ngrok. The local website remains available…"
                    Await OnlineHostingRuntime.InstallNgrok().ConfigureAwait(False)
                    If closing Then Return
                    Dim port = FreeLoopbackPort(), config = Path.Combine(OnlineHostingRuntime.UserDirectory, "ngrok-agent.yml")
                    File.WriteAllText(config, NgrokConfiguration(port))
                    Dim start = HostStartInfo(Path.Combine(OnlineHostingRuntime.UserDirectory, "tools", "ngrok.exe"), "http " & loopback & " --config """ & config & """ --inspect=false --name=rpos-ordering")
                    start.EnvironmentVariables("NGROK_AUTHTOKEN") = token
                    If tunnel IsNot Nothing Then tunnel.Dispose()
                    tunnel = New HostedProcess(start)
                    PublicAddress = ""
                    Using http As New HttpClient(New HttpClientHandler With {.UseProxy = False}) With {.Timeout = TimeSpan.FromSeconds(2), .MaxResponseContentBufferSize = 1000000}
                        For attempt As Integer = 1 To 100
                            If Not tunnel.IsRunning OrElse closing Then Exit For
                            Try
                                Dim json = JObject.Parse(Await http.GetStringAsync("http://127.0.0.1:" & port.ToString() & "/api/tunnels").ConfigureAwait(False))
                                PublicAddress = If(NgrokAddress(json, hosting.Port), "")
                                If PublicAddress <> "" Then Exit For
                            Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse TypeOf ex Is TaskCanceledException OrElse TypeOf ex Is JsonException
                            End Try
                            Await Task.Delay(300).ConfigureAwait(False)
                        Next
                    End Using
                    If PublicAddress = "" Then
                        tunnel.Dispose() : tunnel = Nothing
                        Throw New InvalidOperationException("ngrok did not provide a public address. Check the account token, internet connection and ngrok account limits. Local ordering is still available.")
                    End If
                    Using client As New OnlineClient(loopback, apiKey)
                        Await client.Send("api/pos/hosting", New JObject From {{"publicOrigin", PublicAddress}}, "PUT").ConfigureAwait(False)
                    End Using
                    OnlineSettingsWriter.Save(New JObject From {{"OnlineOrders", New JObject From {{"Hosting", New JObject From {{"PublicEnabled", True}}}}}})
                End If
                Await OnlineOrderSync.RunOnce().ConfigureAwait(False)
                Status = If(PublicAddress <> "", "Local and public ordering are running", "Local ordering is running")
            Catch
                If publicInternet Then
                    If tunnel IsNot Nothing Then tunnel.Dispose() : tunnel = Nothing
                    PublicAddress = ""
                    If IsRunning AndAlso loopback <> "" AndAlso apiKey <> "" Then
                        Try
                            Using client As New OnlineClient(loopback, apiKey)
                                client.Send("api/pos/hosting", New JObject From {{"publicOrigin", ""}}, "PUT").GetAwaiter().GetResult()
                            End Using
                        Catch
                        End Try
                    End If
                    Try
                        OnlineSettingsWriter.Save(New JObject From {{"OnlineOrders", New JObject From {{"Hosting", New JObject From {{"PublicEnabled", False}}}}}})
                    Catch
                    End Try
                End If
                Status = If(IsRunning, "Local website running. Check Advanced Settings for the public connection.", "Ordering website stopped. Check Advanced Settings.")
                Throw
            Finally
                Gate.Release()
            End Try
        End Function
        Private Shared Async Sub Cycle()
            If closing OrElse Not Await Gate.WaitAsync(0).ConfigureAwait(False) Then Return
            Try
                If Not IsRunning Then Status = "The local website stopped. Restart it in Advanced Settings." : Return
                If runningPort > 0 Then
                    Dim refreshed = PrivateAddresses(runningPort)
                    If Not refreshed.SequenceEqual(localAddresses) Then
                        localAddresses = refreshed
                        Try
                            Using client As New OnlineClient(loopback, apiKey)
                                Await client.Send("api/pos/hosting", New JObject From {{"localOrigins", New JArray(localAddresses)}}, "PUT").ConfigureAwait(False)
                            End Using
                        Catch ex As Exception
                            Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online local IP refresh", ex)
                        End Try
                    End If
                End If
                If tunnel IsNot Nothing AndAlso Not tunnel.IsRunning Then
                    PublicAddress = ""
                    Using client As New OnlineClient(loopback, apiKey)
                        Await client.Send("api/pos/hosting", New JObject From {{"publicOrigin", ""}}, "PUT").ConfigureAwait(False)
                    End Using
                    Status = "ngrok disconnected. Local ordering is still running; restart public ordering."
                End If
                Await OnlineOrderSync.RunOnce().ConfigureAwait(False)
            Catch
                Status = "Website running; POS synchronisation needs attention. Open Online orders."
            Finally
                Gate.Release()
            End Try
        End Sub
        Public Shared Async Function StopAll() As Task
            Await Gate.WaitAsync().ConfigureAwait(False)
            Try
                If cycleTimer IsNot Nothing Then cycleTimer.Dispose() : cycleTimer = Nothing
                If tunnel IsNot Nothing Then tunnel.Dispose() : tunnel = Nothing
                PublicAddress = ""
                If IsRunning Then
                    Try
                        Using client As New OnlineClient(loopback, apiKey)
                            Await client.Send("api/pos/shutdown", New JObject()).ConfigureAwait(False)
                        End Using
                    Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse TypeOf ex Is TaskCanceledException OrElse TypeOf ex Is InvalidOperationException
                        ' The owned process job below is the final stop boundary
                        ' even if a graceful HTTP shutdown no longer responds.
                    End Try
                End If
                If node IsNot Nothing Then node.Dispose() : node = Nothing
                OnlineSettingsWriter.Save(New JObject From {{"OnlineOrders", New JObject From {{"Hosting", New JObject From {{"Enabled", False}, {"PublicEnabled", False}}}}}, {"Features", New JObject From {{"OnlineOrders", False}}}})
                localAddresses = {} : runningPort = 0 : Status = "Ordering website stopped. Saved orders were retained."
            Finally
                Gate.Release()
            End Try
        End Function
        Public Shared Sub Shutdown()
            closing = True
            If cycleTimer IsNot Nothing Then cycleTimer.Dispose()
            If tunnel IsNot Nothing Then tunnel.Dispose()
            If node IsNot Nothing Then node.Dispose()
            tunnel = Nothing : node = Nothing
        End Sub
    End Class
End Namespace
