Option Strict On
Imports System
Imports System.Data.SqlClient
Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Net.Sockets
Imports System.Reflection
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration
Imports RestaurantPOS14.OnlineOrdering

Module ManagedHostingSmoke
    Private checks As Integer
    <STAThread>
    Sub Main(args As String())
        If args.Length <> 2 OrElse Not Regex.IsMatch(Path.GetFileName(args(1)), "^CodexHosting_[a-f0-9]{32}$") Then Throw New ArgumentException("Expected original blank script and generated fixture directory.")
        Directory.CreateDirectory(args(1))
        Dim catalog = "CodexOnlineOrders_" & Guid.NewGuid().ToString("N")
        Dim masterString = "Data Source=.\SQLEXPRESS;Initial Catalog=master;Integrated Security=True;Pooling=False"
        Dim builder As New SqlConnectionStringBuilder(masterString) With {.InitialCatalog = catalog}
        Dim secret As New ProtectedSecretStore(Path.Combine(args(1), "secrets.dpapi.json"))
        Dim settings = ApplicationSettings.CreateDefaults()
        settings.Database.ConnectionString = builder.ConnectionString : settings.Database.DefaultCatalog = catalog
        settings.Features.SecondaryDisplay = False
        Dim listener As New TcpListener(IPAddress.Loopback, 0)
        listener.Start() : settings.OnlineOrders.Hosting.Port = DirectCast(listener.LocalEndpoint, IPEndPoint).Port : listener.Stop()
        Dim terminal = Path.Combine(args(1), "terminal.settings.json")
        Dim service As New SettingsService(New ISettingsProvider() {New BuiltInSettingsProvider(settings), New JsonFileSettingsProvider("Fixture", terminal, False)}, secret)
        service.Reload()
        Dim hostedProcess = GetType(OnlineHostingManager).Assembly.GetType("RestaurantPOS14.OnlineOrdering.HostedProcess")
        Dim refusedMissingHelper As Boolean = False
        Try
            Activator.CreateInstance(hostedProcess, New Object() {New ProcessStartInfo(Path.Combine(args(1), "missing-helper.exe"))})
        Catch ex As TargetInvocationException
            refusedMissingHelper = TypeOf ex.InnerException Is System.ComponentModel.Win32Exception
        End Try
        Check(refusedMissingHelper, "Failed helper startup lost its original Windows error")
        For Each pair In New Object()() {New Object() {"_service", service}, New Object() {"_secretStore", secret}, New Object() {"_terminalSettingsPath", terminal}, New Object() {"_machineSettingsPath", Path.Combine(args(1), "machine.json")}}
            GetType(SettingsHost).GetField(CStr(pair(0)), BindingFlags.NonPublic Or BindingFlags.Static).SetValue(Nothing, pair(1))
        Next
        Using master As New SqlConnection(masterString)
            master.Open() : Execute(master, "CREATE DATABASE [" & catalog & "]")
            Try
                For Each batch In Regex.Split(File.ReadAllText(args(0)).Replace("[RPOS_DB]", "[" & catalog & "]"), "^GO\s*$", RegexOptions.Multiline Or RegexOptions.IgnoreCase)
                    If Not String.IsNullOrWhiteSpace(batch) Then Execute(master, batch)
                Next
                Using sql As New SqlConnection(builder.ConnectionString)
                    sql.Open() : DatabaseMaintenance.EnsureCompatibleSchema(sql)
                    Execute(sql, "INSERT Hotel(HotelName,CurrencyCode,BaseCurrency) VALUES(N'Hosting Fixture','MYR',N'Malaysian Ringgit'); UPDATE OtherSetting SET TA='Yes',TaxType='Exclusive',ParcelCharges=0; INSERT Category(CategoryName,VAT,ST,SC) VALUES(N'Hosting Food',0,6,0); INSERT Dish(DishName,Category,DIRate,TARate,MI_Status) VALUES(N'Hosting Tea',N'Hosting Food',1.05,1.05,'Active')")
                    OnlineHostingManager.StartWebsite(False).GetAwaiter().GetResult()
                    Check(OnlineHostingManager.IsRunning, "Managed Node did not run")
                    Check(OnlineHostingManager.LocalAddressesText.Contains("127.0.0.1"), "Loopback address missing")
                    Dim current = SettingsHost.Current.OnlineOrders, identity As String
                    Check(Not File.ReadAllText(terminal).Contains(current.ApiKey), "Website key was written in clear text")
                    Using client As New OnlineClient(current.BaseUrl, current.ApiKey), http As New HttpClient()
                        Dim state = client.Send("api/pos/hosting", Nothing, "GET").GetAwaiter().GetResult()
                        Check(CStr(state("instanceId")) <> "", "Readiness did not verify owned instance")
                        Dim menu = JObject.Parse(http.GetStringAsync(current.BaseUrl & "/api/menu").GetAwaiter().GetResult())
                        identity = CStr(menu("merchantId"))
                        Dim checkout As New JObject From {{"mode", "takeaway"}, {"menuVersion", CStr(menu("version"))}, {"items", New JArray(New JObject From {{"id", CStr(menu("items")(0)("id"))}, {"quantity", 1}})}, {"customer", New JObject From {{"name", "Synthetic customer"}, {"phone", "0000000000"}}}}
                        Using request As New HttpRequestMessage(HttpMethod.Post, current.BaseUrl & "/api/orders")
                            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString())
                            request.Content = New StringContent(checkout.ToString(), Encoding.UTF8, "application/json")
                            Using response = http.SendAsync(request).GetAwaiter().GetResult()
                                Check(response.IsSuccessStatusCode, "Local customer checkout failed")
                            End Using
                        End Using
                        OnlineOrderSync.RunOnce().GetAwaiter().GetResult()
                        Check(CInt(Scalar(sql, "SELECT COUNT(*) FROM HitechOnlineOrders")) = 1, "Order did not reach durable POS inbox")
                        Check(CInt(Scalar(sql, "SELECT COUNT(*) FROM RestaurantPOS_BillingInfoTA")) = 0, "Receiving created a financial record")
                        client.Send("api/pos/hosting", New JObject From {{"publicOrigin", "https://fixture.ngrok-free.app"}}, "PUT").GetAwaiter().GetResult()
                        Check(CStr(client.Send("api/pos/qr-links", Nothing, "GET").GetAwaiter().GetResult()("links")(0)("url")).StartsWith("https://fixture.ngrok-free.app/"), "Public QR origin did not update")
                    End Using
                    OnlineHostingManager.StopAll().GetAwaiter().GetResult()
                    Check(Not OnlineHostingManager.IsRunning, "Stop left a child running")
                    Dim busyListener As New TcpListener(IPAddress.Any, settings.OnlineOrders.Hosting.Port)
                    busyListener.Start()
                    Try
                        Dim refused As Boolean = False
                        Try
                            OnlineHostingManager.StartWebsite(False).GetAwaiter().GetResult()
                        Catch ex As InvalidOperationException
                            refused = ex.Message.Contains("port")
                        End Try
                        Check(refused AndAlso busyListener.Server.IsBound, "Busy-port handling affected an unrelated listener")
                    Finally
                        busyListener.Stop()
                    End Try
                    OnlineHostingManager.StartWebsite(False).GetAwaiter().GetResult()
                    Using http As New HttpClient()
                        Dim menu = JObject.Parse(http.GetStringAsync(SettingsHost.Current.OnlineOrders.BaseUrl & "/api/menu").GetAwaiter().GetResult())
                        Check(CStr(menu("merchantId")) = identity, "Restart replaced restaurant identity")
                    End Using
                    Check(CInt(Scalar(sql, "SELECT COUNT(*) FROM HitechOnlineOrders")) = 1, "Restart lost or duplicated order")
                    Dim candidate As New JObject From {{"tunnels", New JArray(New JObject From {{"public_url", "https://fixture.ngrok-free.app"}, {"config", New JObject From {{"addr", "http://127.0.0.1:8080"}}}})}}
                    Check(OnlineHostingManager.NgrokAddress(candidate, 8080) = "https://fixture.ngrok-free.app", "Valid agent response not recognised")
                    Check(OnlineHostingManager.NgrokAddress(candidate, 8081) Is Nothing, "Unrelated tunnel accepted")
                    candidate("tunnels")(0)("public_url") = "https://attacker.example"
                    Check(OnlineHostingManager.NgrokAddress(candidate, 8080) Is Nothing, "Non-ngrok address accepted")
                    Dim rights = GetType(RestaurantPOS14.frmAdvancedSettings).Assembly.GetType("RestaurantPOS14.ModFunc")
                    rights.GetField("CachedUserRightsLoaded", BindingFlags.NonPublic Or BindingFlags.Static).SetValue(Nothing, True)
                    Using window As New RestaurantPOS14.frmAdvancedSettings()
                        window.Text = "TEST — synthetic Advanced Settings"
                        window.Show() : Application.DoEvents()
                        Dim tabs = window.Controls.OfType(Of TabControl)().Single()
                        Check(tabs.TabPages(1).Text = "Online ordering", "Advanced Settings online tab missing")
                        tabs.SelectedIndex = 1
                        Application.DoEvents()
                        Using bitmap As New Bitmap(window.Width, window.Height)
                            window.DrawToBitmap(bitmap, New Rectangle(0, 0, window.Width, window.Height))
                            bitmap.Save(Path.Combine(args(1), "advanced-online-hosting.png"))
                        End Using
                    End Using
                    Console.WriteLine("PHASE|OfficialNgrokPublisherAndOfflineConfiguration")
                    OnlineHostingRuntime.InstallNgrok().GetAwaiter().GetResult()
                    Dim ngrok = Path.Combine(OnlineHostingRuntime.UserDirectory, "tools", "ngrok.exe")
                    Check(OnlineHostingRuntime.VerifyNgrok(ngrok), "ngrok publisher verification failed")
                    Dim config = Path.Combine(args(1), "agent-test.yml")
                    File.WriteAllText(config, OnlineHostingManager.NgrokConfiguration(4047))
                    Using process = Diagnostics.Process.Start(New ProcessStartInfo(ngrok, "config check --config """ & config & """") With {.UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True})
                        Dim output = process.StandardOutput.ReadToEnd(), errors = process.StandardError.ReadToEnd()
                        If Not process.WaitForExit(15000) Then process.Kill() : Throw New Exception("ngrok offline validation timed out")
                        Check(process.ExitCode = 0, "ngrok rejected generated agent configuration: " & errors & output)
                    End Using
                    OnlineHostingManager.StopAll().GetAwaiter().GetResult()
                End Using
                Console.WriteLine("PASS|ManagedHosting|Checks=" & checks & "|OwnedPortableRuntime|LocalCheckout|POSInbox|PersistentRestart|SyntheticNgrokDiscovery|NoCustomerDatabase")
            Finally
                OnlineHostingManager.Shutdown()
                master.ChangeDatabase("master")
                Execute(master, "ALTER DATABASE [" & catalog & "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" & catalog & "]")
            End Try
        End Using
    End Sub
    Private Sub Execute(connection As SqlConnection, text As String)
        Using command As New SqlCommand(text, connection)
            command.CommandTimeout = 120 : command.ExecuteNonQuery()
        End Using
    End Sub
    Private Function Scalar(connection As SqlConnection, text As String) As Object
        Using command As New SqlCommand(text, connection)
            Return command.ExecuteScalar()
        End Using
    End Function
    Private Sub Check(condition As Boolean, message As String)
        checks += 1 : If Not condition Then Throw New InvalidOperationException(message)
    End Sub
End Module
