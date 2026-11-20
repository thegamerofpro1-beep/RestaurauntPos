Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Data.SqlClient
Imports System.IO
Imports System.Linq
Imports System.Net.Http
Imports System.Reflection
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14
Imports RestaurantPOS14.Configuration
Imports RestaurantPOS14.OnlineOrdering

Module OnlineOrderingSmoke
    Private checks As Integer
    <STAThread>
    Public Sub Main(args As String())
        If args.Length <> 2 Then Throw New ArgumentException("Expected original BlankDBscript.sql and synthetic service connection.json.")
        Dim fixture = "CodexOnlineOrders_" & Guid.NewGuid().ToString("N")
        Dim masterString = "Data Source=.\SQLEXPRESS;Initial Catalog=master;Integrated Security=True;Pooling=False"
        Dim builder As New SqlConnectionStringBuilder(masterString) With {.InitialCatalog = fixture}
        Configure(builder.ConnectionString, fixture)
        Dim web = JObject.Parse(File.ReadAllText(args(1)))
        Using master As New SqlConnection(masterString)
            master.Open()
            Execute(master, "CREATE DATABASE [" & fixture & "]")
            Try
                Dim script = File.ReadAllText(args(0)).Replace("[RPOS_DB]", "[" & fixture & "]")
                Console.WriteLine("PHASE|CreateOriginalSchema")
                Using scriptConnection As New SqlConnection(masterString)
                    scriptConnection.Open()
                    For Each batch In Regex.Split(script, "^GO\s*$", RegexOptions.Multiline Or RegexOptions.IgnoreCase)
                        If Not String.IsNullOrWhiteSpace(batch) Then Execute(scriptConnection, batch)
                    Next
                End Using
                Using connection As New SqlConnection(builder.ConnectionString)
                    connection.Open()
                    DatabaseMaintenance.EnsureCompatibleSchema(connection)
                    Execute(connection, "IF NOT EXISTS(SELECT 1 FROM Hotel) INSERT Hotel(HotelName,CurrencyCode,BaseCurrency) VALUES(N'Web Test Kitchen','MYR',N'Malaysian Ringgit'); UPDATE Hotel SET HotelName=N'Web Test Kitchen',CurrencyCode='MYR',BaseCurrency=N'Malaysian Ringgit'; INSERT Currency(CurrencyCode,Currencyname,Rate) VALUES('MYR',N'Malaysian Ringgit',1); UPDATE OtherSetting SET TaxType='Exclusive',ParcelCharges=0,VAT=10,ServiceTax=6,TA='Yes',TLAP='No'; INSERT Category(CategoryName,VAT,ST,SC) VALUES(N'Web Test Food',10,6,0); INSERT Dish(DishName,Category,DIRate,TARate,HDRate,MI_Status) VALUES(N'Web Test Cereal',N'Web Test Food',25,25,25,'Active'); INSERT R_Table(TableNo,Status,BkColor,FloorNo,ShapeX) VALUES(N'WEB 台 10','Activate',123,'Ground','Rectangle')")
                    OnlineStore.EnsureSchema(connection)
                    Dim before = Convert.ToString(Scalar(connection, "SELECT COUNT(*) FROM RestaurantPOS_BillingInfoTA"))
                    Dim menu = OnlineMenu.Read(connection)
                    Using client As New OnlineClient(CStr(web("url")), CStr(web("key")))
                        client.Send("api/pos/menu", menu, "PUT").GetAwaiter().GetResult()
                        Dim item = DirectCast(menu("items"), JArray).Cast(Of JObject)().First(Function(x) CStr(x("name")) = "Web Test Cereal")
                        Dim checkout As New JObject From {{"menuVersion", CStr(menu("version"))}, {"mode", "takeaway"}, {"items", New JArray(New JObject From {{"id", CStr(item("id"))}, {"quantity", 1}})}, {"customer", New JObject From {{"name", "Fixture customer"}, {"phone", "0123456789"}}}, {"notes", "Synthetic order"}}
                        Dim tracking As JObject
                        Using publicClient As New HttpClient()
                            Dim request As New HttpRequestMessage(HttpMethod.Post, CStr(web("url")) & "/api/orders")
                            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString())
                            request.Content = New StringContent(checkout.ToString(), Encoding.UTF8, "application/json")
                            Using response = publicClient.SendAsync(request).GetAwaiter().GetResult()
                                Assert(response.IsSuccessStatusCode, "Customer order submission failed")
                                tracking = JObject.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult())
                            End Using
                            request.Dispose()
                        End Using
                        Dim polled = client.Send("api/pos/poll", New JObject()).GetAwaiter().GetResult(), order = DirectCast(polled("orders")(0), JObject)
                        OnlineMenu.ValidateOrder(menu, order)
                        Dim ids = OnlineStore.Receive(connection, client.Origin, polled)
                        OnlineStore.Receive(connection, client.Origin, polled)
                        Assert(CInt(Scalar(connection, "SELECT COUNT(*) FROM HitechOnlineOrders")) = 1, "Redelivery duplicated an order")
                        Assert(CStr(Scalar(connection, "SELECT COUNT(*) FROM RestaurantPOS_BillingInfoTA")) = before, "Receiving created a financial record")
                        client.Send("api/pos/ack", New JObject From {{"ids", ids}}).GetAwaiter().GetResult()
                        Assert(DirectCast(client.Send("api/pos/poll", New JObject()).GetAwaiter().GetResult()("orders"), JArray).Count = 0, "Durable acknowledgement failed")
                        Dim id = Guid.Parse(CStr(order("id"))), bad = DirectCast(order.DeepClone(), JObject)
                        bad("quote")("lines")(0)("rateCents") = 1
                        Dim refused As Boolean = False
                        Try
                            OnlineMenu.ValidateOrder(menu, bad)
                        Catch ex As InvalidOperationException
                            refused = True
                        End Try
                        Assert(refused, "Tampered price accepted")
                        Console.WriteLine("PHASE|NativeCartTransfer")
                        Application.EnableVisualStyles()
                        Using pos As New frmPOS()
                            GetControl(Of Label)(pos, "lblUserVAL").Text = "fixture"
                            GetControl(Of Label)(pos, "lblUserType").Text = "Admin"
                            pos.GetBaseCurrency() : pos.GetTaxType()
                            Dim host = DirectCast(GetType(frmPOS).GetField("onlineOrderHost", BindingFlags.NonPublic Or BindingFlags.Instance).GetValue(pos), OnlineOrderHost)
                            host.LoadOrder(id, False)
                            Dim cart = GetControl(Of DataGridView)(pos, "DataGridView3")
                            Assert(cart.Rows.Count = 1 AndAlso CDec(cart.Rows(0).Cells(1).Value) = 25D AndAlso CInt(cart.Rows(0).Cells(2).Value) = 1, "Wrong native cart fields")
                            Assert(GetControl(Of TextBox)(pos, "txtTACustomerName").Text = "Fixture customer", "Customer name was not transferred")
                            Assert(host.GuardSave("TA", False), "Native online save guard refused the exact received order")
                            Dim legacy = Integer.Parse(GetControl(Of TextBox)(pos, "txtBillID1").Text)
                            Dim note = GetControl(Of TextBoxBase)(pos, "txtNotes").Text
                            Using command As New SqlCommand("INSERT RestaurantPOS_BillingInfoTA(Id,BillNo,BillDate,GrandTotal,BillNote,TA_Status) VALUES(@id,'WEB-TEST',GETDATE(),29,@note,'Paid Directly'); INSERT RestaurantPOS_OrderedProductBillTA(BillID,Dish,Rate,Quantity,Amount,STPer,STAmount,VATPer,VATAmount,TotalAmount) VALUES(@id,N'Web Test Cereal',25,1,25,6,1.5,10,2.5,29)", connection)
                                command.Parameters.AddWithValue("@id", legacy) : command.Parameters.AddWithValue("@note", note) : command.ExecuteNonQuery()
                            End Using
                            Assert(OnlineStore.Reconcile(connection).Contains(id), "Saved native record was not linked")
                            Assert(CStr(Scalar(connection, "SELECT DesiredStatus FROM HitechOnlineOrders")) = "Accepted", "Payment incorrectly marked food as fulfilled")
                            OnlineStore.Progress(connection, id, "Preparing")
                            OnlineStore.Progress(connection, id, "Ready")
                            OnlineStore.Progress(connection, id, "Completed")
                            Assert(host.GuardSave("TA", False), "Saved cart was not released")
                        End Using
                        client.Send("api/pos/orders/" & id.ToString() & "/status", New JObject From {{"status", "Accepted"}}).GetAwaiter().GetResult()
                        client.Send("api/pos/orders/" & id.ToString() & "/status", New JObject From {{"status", "Completed"}}).GetAwaiter().GetResult()
                        OnlineStore.MarkSynced(connection, id, "Completed")
                        Assert(OnlineStore.PendingStatuses(connection, client.Origin).Rows.Count = 0, "Status outbox did not finish")
                        Using publicClient As New HttpClient()
                            Dim result = JObject.Parse(publicClient.GetStringAsync(CStr(web("url")) & "/api/orders/" & CStr(tracking("tracking"))).GetAwaiter().GetResult())
                            Assert(CStr(result("status")) = "Completed", "Customer tracking did not reflect POS status")
                        End Using
                        Console.WriteLine("PHASE|DineInQrAndInterruptedCart")
                        Dim links = client.Send("api/pos/qr-links", Nothing, "GET").GetAwaiter().GetResult()
                        Dim tableLink = New Uri(CStr(links("links")(1)("url")))
                        Dim query = System.Web.HttpUtility.ParseQueryString(tableLink.Query)
                        Dim dinein = DirectCast(checkout.DeepClone(), JObject)
                        dinein("mode") = "dinein" : dinein("table") = query("table") : dinein("tableToken") = query("token")
                        Submit(web, dinein)
                        polled = client.Send("api/pos/poll", New JObject()).GetAwaiter().GetResult()
                        order = DirectCast(polled("orders")(0), JObject) : id = Guid.Parse(CStr(order("id")))
                        OnlineMenu.ValidateOrder(menu, order)
                        client.Send("api/pos/ack", New JObject From {{"ids", OnlineStore.Receive(connection, client.Origin, polled)}}).GetAwaiter().GetResult()
                        Using pos As New frmPOS()
                            GetControl(Of Label)(pos, "lblUserVAL").Text = "fixture"
                            GetControl(Of Label)(pos, "lblUserType").Text = "Admin"
                            pos.GetBaseCurrency() : pos.GetTaxType()
                            Dim host = DirectCast(GetType(frmPOS).GetField("onlineOrderHost", BindingFlags.NonPublic Or BindingFlags.Instance).GetValue(pos), OnlineOrderHost)
                            host.LoadOrder(id, False)
                            Assert(GetControl(Of Label)(pos, "lblTableNo").Text = "WEB 台 10", "QR table identity was not preserved")
                            Assert(GetControl(Of DataGridView)(pos, "DataGridView1").Rows.Count = 1 AndAlso host.GuardSave("KOT", False), "Dine-in cart did not match order")
                            refused = False
                            Try
                                OnlineStore.Claim(connection, id, Guid.NewGuid(), "second-terminal", True)
                            Catch ex As SqlException
                                refused = True
                            End Try
                            Assert(refused, "A second terminal took over an active cart")
                            host.ReturnCartToInbox()
                            Assert(CStr(Scalar(connection, "SELECT State FROM HitechOnlineOrders WHERE OrderId='" & id.ToString() & "'")) = "New", "Unsaved order was not returned")
                            host.LoadOrder(id, False)
                            Dim legacy = Integer.Parse(GetControl(Of TextBox)(pos, "txtTicketID").Text)
                            Using command As New SqlCommand("INSERT RestaurantPOS_OrderInfoKOT(ID,TicketNo,BillDate,GrandTotal,TableNo,TicketNote,KOT_Status) VALUES(@id,'WEB-KOT',GETDATE(),29,N'WEB 台 10',@note,'Open')", connection)
                                command.Parameters.AddWithValue("@id", legacy) : command.Parameters.AddWithValue("@note", GetControl(Of TextBoxBase)(pos, "txtNotes").Text) : command.ExecuteNonQuery()
                            End Using
                            Assert(Not OnlineStore.Reconcile(connection).Contains(id), "A partial header was treated as a fully saved order")
                            refused = False
                            Try
                                host.ReturnCartToInbox()
                            Catch ex As InvalidOperationException
                                refused = True
                            End Try
                            Assert(refused, "A partial saved record could create a second cart")
                            refused = False
                            Try
                                OnlineStore.Claim(connection, id, Guid.NewGuid(), "resume", True)
                            Catch ex As InvalidOperationException
                                refused = True
                            End Try
                            Assert(refused, "Resume ignored a partial native record")
                            Execute(connection, "INSERT RestaurantPOS_OrderedProductKOT(TicketID,Dish,Rate,Quantity,Amount,STPer,STAmount,VATPer,VATAmount,TotalAmount) VALUES(" & legacy.ToString() & ",N'Web Test Cereal',25,1,25,6,1.5,10,2.5,29)")
                            Assert(OnlineStore.Reconcile(connection).Contains(id), "Complete dine-in KOT was not linked")
                            Execute(connection, "UPDATE RestaurantPOS_OrderInfoKOT SET KOT_Status='Void' WHERE ID=" & legacy.ToString())
                            OnlineStore.Reconcile(connection)
                            Assert(CStr(Scalar(connection, "SELECT DesiredStatus FROM HitechOnlineOrders WHERE OrderId='" & id.ToString() & "'")) = "Cancelled", "Voided POS order was not cancelled online")
                        End Using
                        Console.WriteLine("PHASE|CentRoundingInNativeTakeaway")
                        Execute(connection, "UPDATE Dish SET DIRate=0.25,TARate=0.25 WHERE DishName=N'Web Test Cereal'")
                        menu = OnlineMenu.Read(connection) : client.Send("api/pos/menu", menu, "PUT").GetAwaiter().GetResult()
                        checkout("menuVersion") = CStr(menu("version")) : Submit(web, checkout)
                        polled = client.Send("api/pos/poll", New JObject()).GetAwaiter().GetResult()
                        order = DirectCast(polled("orders")(0), JObject) : id = Guid.Parse(CStr(order("id")))
                        OnlineMenu.ValidateOrder(menu, order)
                        client.Send("api/pos/ack", New JObject From {{"ids", OnlineStore.Receive(connection, client.Origin, polled)}}).GetAwaiter().GetResult()
                        Using pos As New frmPOS()
                            GetControl(Of Label)(pos, "lblUserVAL").Text = "fixture"
                            GetControl(Of Label)(pos, "lblUserType").Text = "Admin"
                            pos.GetBaseCurrency() : pos.GetTaxType()
                            Dim host = DirectCast(GetType(frmPOS).GetField("onlineOrderHost", BindingFlags.NonPublic Or BindingFlags.Instance).GetValue(pos), OnlineOrderHost)
                            host.LoadOrder(id, False)
                            pos.Calc1()
                            Assert(CDec(GetControl(Of TextBox)(pos, "txtGrandTotal1").Text) = 0.3D AndAlso host.GuardSave("TA", False), "Exact cent tax/10-sen rounding diverged in native cart")
                            host.ReturnCartToInbox()
                        End Using
                    End Using
                End Using
                Console.WriteLine("PASS|OnlineOrderingIntegration|Checks=" & checks & "|SQL2008R2|WebsiteToDurableInbox|IdempotentDelivery|PriceValidation|NativeCartTransfer|PostSaveLink|CustomerTracking|OnlySyntheticDatabase")
            Finally
                If Not Regex.IsMatch(fixture, "^CodexOnlineOrders_[a-f0-9]{32}$") Then Throw New InvalidOperationException("Invalid fixture cleanup")
                Execute(master, "ALTER DATABASE [" & fixture & "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" & fixture & "]")
            End Try
        End Using
    End Sub
    Private Sub Configure(connection As String, fixture As String)
        Dim defaults = ApplicationSettings.CreateDefaults()
        defaults.Database.ConnectionString = connection : defaults.Database.DefaultCatalog = fixture : defaults.Database.CommandTimeoutSeconds = 30
        defaults.Features.SecondaryDisplay = False
        Dim service As New SettingsService(New ISettingsProvider() {New BuiltInSettingsProvider(defaults)}, Nothing)
        service.Reload()
        GetType(SettingsHost).GetField("_service", BindingFlags.NonPublic Or BindingFlags.Static).SetValue(Nothing, service)
        GetType(SettingsHost).GetField("_runtime", BindingFlags.NonPublic Or BindingFlags.Static).SetValue(Nothing, New RuntimeSettingsProvider())
        Dim rights = GetType(frmPOS).Assembly.GetType("RestaurantPOS14.ModFunc")
        rights.GetField("CachedUserRightsLoaded", BindingFlags.NonPublic Or BindingFlags.Static).SetValue(Nothing, True)
    End Sub
    Private Sub Submit(web As JObject, body As JObject)
        Using client As New HttpClient(), request As New HttpRequestMessage(HttpMethod.Post, CStr(web("url")) & "/api/orders")
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString())
            request.Content = New StringContent(body.ToString(), Encoding.UTF8, "application/json")
            Using response = client.SendAsync(request).GetAwaiter().GetResult()
                Assert(response.IsSuccessStatusCode, "Additional synthetic order submission failed")
            End Using
        End Using
    End Sub
    Private Function GetControl(Of T As Control)(form As Form, name As String) As T
        Return DirectCast(form.GetType().GetProperty(name, BindingFlags.NonPublic Or BindingFlags.Public Or BindingFlags.Instance).GetValue(form), T)
    End Function
    Private Sub Execute(connection As SqlConnection, sql As String)
        Using command As New SqlCommand(sql, connection)
            command.CommandTimeout = 120 : command.ExecuteNonQuery()
        End Using
    End Sub
    Private Function Scalar(connection As SqlConnection, sql As String) As Object
        Using command As New SqlCommand(sql, connection)
            command.CommandTimeout = 30 : Return command.ExecuteScalar()
        End Using
    End Function
    Private Sub Assert(value As Boolean, message As String)
        checks += 1
        If Not value Then Throw New InvalidOperationException(message)
    End Sub
End Module
