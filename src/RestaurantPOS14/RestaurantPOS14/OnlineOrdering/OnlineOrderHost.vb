Option Strict On
Imports System
Imports System.Data
Imports System.Data.SqlClient
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OnlineOrderHost
        Implements IDisposable
        Private ReadOnly owner As frmPOS
        Private ReadOnly button As Button
        Private ReadOnly token As Guid = Guid.NewGuid()
        Private ReadOnly gate As New SemaphoreSlim(1, 1)
        Private ReadOnly timer As System.Threading.Timer
        Private disposed As Boolean
        Private lastMenu As String = ""
        Private lastError As DateTime = DateTime.MinValue
        Private active As JObject
        Private activeId As Guid
        Private activeType As String
        Private normalizing As Boolean
        Public Property ConnectionStatus As String = "Website not connected"

        Private Sub New(pos As frmPOS)
            owner = pos
            button = New Button With {.Text = "Online orders", .Width = 145, .Height = 29, .Top = 3, .Left = Math.Max(200, pos.ClientSize.Width - 505), .Anchor = AnchorStyles.Top Or AnchorStyles.Right, .BackColor = Drawing.Color.FromArgb(23, 87, 69), .ForeColor = Drawing.Color.White, .FlatStyle = FlatStyle.Flat}
            pos.Controls.Add(button) : button.BringToFront()
            AddHandler button.Click, Sub() ShowInbox()
            timer = New System.Threading.Timer(Sub() RunCycle(), Nothing, Timeout.Infinite, Timeout.Infinite)
            AddHandler pos.Shown, Sub() Wake()
        End Sub
        Public Shared Function Attach(pos As frmPOS) As OnlineOrderHost
            If Not ProductEdition.SupportsOnlineOrdering Then Return Nothing
            Return New OnlineOrderHost(pos)
        End Function
        Public Sub Wake()
            If disposed Then Return
            lastMenu = ""
            timer.Change(100, 15000)
        End Sub
        Public Sub ShowInbox()
            Try
                Using connection = OnlineStore.OpenConnection()
                    OnlineStore.EnsureSchema(connection)
                End Using
                Using dialog As New OnlineInboxForm(Me, owner)
                    dialog.ShowDialog(owner)
                End Using
            Catch ex As Exception
                MessageBox.Show(owner, ex.Message, "Online orders", MessageBoxButtons.OK, MessageBoxIcon.Information)
            End Try
        End Sub
        Private Async Sub RunCycle()
            If disposed OrElse Not Await gate.WaitAsync(0).ConfigureAwait(False) Then Return
            Try
                Dim settings = SettingsHost.Current
                If Not settings.Features.OnlineOrders OrElse String.IsNullOrWhiteSpace(settings.OnlineOrders.BaseUrl) Then
                    ConnectionStatus = "Website not connected"
                    Return
                End If
                Using connection = OnlineStore.OpenConnection()
                    OnlineStore.EnsureSchema(connection)
                    OnlineStore.Heartbeat(connection, token)
                    Dim linked = OnlineStore.Reconcile(connection)
                    Using client As New OnlineClient(settings.OnlineOrders.BaseUrl, settings.OnlineOrders.ApiKey)
                        Dim menu = OnlineMenu.Read(connection), version = CStr(menu("version"))
                        If version <> lastMenu Then
                            Await client.Send("api/pos/menu", menu, "PUT").ConfigureAwait(False)
                            lastMenu = version
                        End If
                        Dim response = Await client.Send("api/pos/poll", New JObject()).ConfigureAwait(False)
                        Dim ids = OnlineStore.Receive(connection, client.Origin, response)
                        If ids.Count > 0 Then Await client.Send("api/pos/ack", New JObject From {{"ids", ids}}).ConfigureAwait(False)
                        For Each row As DataRow In OnlineStore.PendingStatuses(connection, client.Origin).Rows
                            Dim desired = CStr(row("DesiredStatus")), remote = CStr(row("RemoteStatus")), id = DirectCast(row("OrderId"), Guid)
                            If remote = "Pending" AndAlso desired <> "Rejected" Then
                                Await client.Send("api/pos/orders/" & id.ToString() & "/status", New JObject From {{"status", "Accepted"}}).ConfigureAwait(False)
                                OnlineStore.MarkSynced(connection, id, "Accepted")
                            End If
                            If desired <> "Accepted" OrElse remote <> "Pending" Then
                                Await client.Send("api/pos/orders/" & id.ToString() & "/status", New JObject From {{"status", desired}, {"reason", CStr(row("Reason"))}}).ConfigureAwait(False)
                                OnlineStore.MarkSynced(connection, id, desired)
                            End If
                        Next
                        Dim pending As Integer
                        Using command As New SqlCommand("SELECT COUNT(*) FROM dbo.HitechOnlineOrders WHERE State IN('New','Loading')", connection)
                            pending = CInt(command.ExecuteScalar())
                        End Using
                        ConnectionStatus = "Website connected · " & DateTime.Now.ToShortTimeString()
                        If Not owner.IsDisposed AndAlso owner.IsHandleCreated Then owner.BeginInvoke(New Action(Sub()
                            If disposed Then Return
                            If active IsNot Nothing AndAlso linked.Contains(activeId) Then active = Nothing
                            button.Text = If(pending > 0, "Online orders (" & pending.ToString() & ")", "Online orders")
                        End Sub))
                    End Using
                End Using
            Catch ex As Exception
                ConnectionStatus = "Website disconnected — saved orders remain in the inbox"
                If DateTime.UtcNow - lastError > TimeSpan.FromMinutes(5) Then
                    Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online order connection", ex) : lastError = DateTime.UtcNow
                End If
            Finally
                gate.Release()
            End Try
        End Sub
        Public Function GuardSave(mode As String, Optional showMessage As Boolean = True) As Boolean
            If active Is Nothing Then Return True
            Try
                Using connection = OnlineStore.OpenConnection()
                    Dim linked = OnlineStore.Reconcile(connection)
                    If linked.Contains(activeId) OrElse IsSaved(connection, activeId) Then active = Nothing : Return True
                    If mode <> activeType Then Throw New InvalidOperationException("Finish saving the loaded online order before saving another bill.")
                    Dim nativeId = If(mode = "TA", Integer.Parse(owner.txtBillID1.Text), Integer.Parse(owner.txtTicketID.Text))
                    OnlineStore.AssertClaim(connection, activeId, token, nativeId)
                    If Not owner.txtNotes.Text.Contains(OnlineStore.Marker(activeId)) Then Throw New InvalidOperationException("The online order note was cleared. Return this cart to the inbox and load it again.")
                    Dim grid = If(mode = "TA", owner.DataGridView3, owner.DataGridView1)
                    Dim lines = DirectCast(active("quote")("lines"), JArray)
                    Dim rows = grid.Rows.Cast(Of DataGridViewRow)().Where(Function(row) Not row.IsNewRow).ToList()
                    If rows.Count <> lines.Count Then Throw New InvalidOperationException("Save this online order as received. Return it to the inbox before changing its items.")
                    For index As Integer = 0 To lines.Count - 1
                        Dim line = lines(index), row = rows(index)
                        If Convert.ToString(row.Cells(0).Value) <> CStr(line("name")) OrElse Convert.ToDecimal(row.Cells(1).Value) <> CDec(line("rateCents")) / 100D OrElse Convert.ToDecimal(row.Cells(2).Value) <> CDec(line("quantity")) OrElse Convert.ToDecimal(row.Cells(12).Value) <> CDec(line("totalCents")) / 100D Then Throw New InvalidOperationException("The online cart differs from the customer's order. Return it to the inbox before changing its items.")
                    Next
                    If mode = "TA" AndAlso Convert.ToDecimal(owner.txtGrandTotal1.Text) <> CDec(active("quote")("grandTotalCents")) / 100D Then Throw New InvalidOperationException("The payable total differs from the customer's online quote. Return this order before changing charges or discounts.")
                End Using
                Return True
            Catch ex As Exception
                If Not showMessage Then Throw
                MessageBox.Show(owner, ex.Message, "Online order", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Return False
            End Try
        End Function
        Public Function NormalizeTakeawayTotals() As Boolean
            If active Is Nothing OrElse activeType <> "TA" Then Return False
            If normalizing Then Return True
            Dim lines = DirectCast(active("quote")("lines"), JArray)
            Dim rows = owner.DataGridView3.Rows.Cast(Of DataGridViewRow)().Where(Function(row) Not row.IsNewRow).ToList()
            If rows.Count <> lines.Count Then Return False
            For index As Integer = 0 To rows.Count - 1
                If Convert.ToString(rows(index).Cells(0).Value) <> CStr(lines(index)("name")) OrElse Convert.ToDecimal(rows(index).Cells(1).Value) <> CDec(lines(index)("rateCents")) / 100D OrElse Convert.ToDecimal(rows(index).Cells(2).Value) <> CDec(lines(index)("quantity")) Then Return False
            Next
            For Each field In New TextBox() {owner.txtTADiscountPer, owner.txtTADiscountAmount, owner.txtTip1, owner.txtLA1, owner.txtGFA1}
                If Microsoft.VisualBasic.Conversion.Val(field.Text) <> 0 Then Return False
            Next
            If Microsoft.VisualBasic.Conversion.Val(owner.txtParcelCharges.Text) <> CDbl(active("quote")("chargeCents")) / 100.0 Then Return False
            normalizing = True
            Try
                Dim subtotal As Decimal = 0D
                For index As Integer = 0 To rows.Count - 1
                    Dim row = rows(index), line = lines(index)
                    row.Cells(5).Value = 0D
                    row.Cells(7).Value = CDec(line("sstCents")) / 100D
                    row.Cells(9).Value = CDec(line("serviceCents")) / 100D
                    row.Cells(11).Value = 0D
                    row.Cells(12).Value = CDec(line("totalCents")) / 100D
                    subtotal += CDec(line("totalCents")) / 100D
                Next
                owner.lblBalance1.Text = subtotal.ToString(Globalization.CultureInfo.InvariantCulture)
                owner.txtSubTotal1.Text = owner.lblBalance1.Text
                Dim payable = CDec(active("quote")("grandTotalCents")) / 100D
                Billing.PayableTotal.Apply(owner.txtGrandTotal1, payable, owner.txtColoredCustomerDisplay.Text = "Yes")
                Dim change = CDec(Microsoft.VisualBasic.Conversion.Val(owner.txtCash1.Text)) + CDec(Microsoft.VisualBasic.Conversion.Val(owner.txtCard1.Text)) - payable
                owner.txtChange1.Text = If(change < 0D, "", change.ToString("0.00", Globalization.CultureInfo.InvariantCulture))
                owner.CalcItemsAndQty()
                Return True
            Finally
                normalizing = False
            End Try
        End Function
        Private Shared Function IsSaved(connection As SqlConnection, id As Guid) As Boolean
            Using command As New SqlCommand("SELECT State FROM dbo.HitechOnlineOrders WHERE OrderId=@id", connection)
                command.Parameters.AddWithValue("@id", id)
                Return Convert.ToString(command.ExecuteScalar()) = "Bound"
            End Using
        End Function
        Public Sub LoadOrder(id As Guid, resumeOrder As Boolean)
            If active IsNot Nothing Then
                Using connection = OnlineStore.OpenConnection()
                    OnlineStore.Reconcile(connection)
                    If IsSaved(connection, activeId) Then active = Nothing
                End Using
            End If
            If active IsNot Nothing Then Throw New InvalidOperationException("Finish saving the current online order first.")
            For Each grid In New DataGridView() {owner.DataGridView1, owner.DataGridView2, owner.DataGridView3, owner.DataGridView4, owner.DataGridView5}
                If grid.Rows.Cast(Of DataGridViewRow)().Any(Function(row) Not row.IsNewRow) Then Throw New InvalidOperationException("Finish or clear the current POS carts before loading an online order.")
            Next
            Using connection = OnlineStore.OpenConnection()
                OnlineStore.Reconcile(connection)
                Dim order As JObject
                Using command As New SqlCommand("SELECT Payload FROM dbo.HitechOnlineOrders WHERE OrderId=@id", connection)
                    command.Parameters.AddWithValue("@id", id)
                    order = JObject.Parse(CStr(command.ExecuteScalar()))
                End Using
                OnlineMenu.ValidateOrder(OnlineMenu.Read(connection), order)
                order = OnlineStore.Claim(connection, id, token, owner.lblUserVAL.Text, resumeOrder)
                Dim takeaway = CStr(order("mode")) = "takeaway"
                activeType = If(takeaway, "TA", "KOT")
                active = order : activeId = id
                If takeaway Then
                    owner.TabControl1.SelectedIndex = 2
                    owner.Reset2()
                    owner.txtTACustomerName.Text = CStr(order("customer")("name"))
                    owner.txtTAContactNo.Text = CStr(order("customer")("phone"))
                Else
                    owner.TabControl1.SelectedIndex = 0
                    owner.Reset(True)
                    owner.auto()
                    owner.lblTableNo.Text = CStr(order("table"))
                    owner.txtNoofPeople.Text = "1"
                End If
                Dim grid = If(takeaway, owner.DataGridView3, owner.DataGridView1)
                For Each line As JObject In DirectCast(order("quote")("lines"), JArray)
                    Dim values As Object() = {CStr(line("name")), CDec(line("rateCents")) / 100D, CInt(line("quantity")), CDec(line("amountCents")) / 100D, 0D, 0D, CDec(line("sstBps")) / 100D, CDec(line("sstCents")) / 100D, CDec(line("serviceBps")) / 100D, CDec(line("serviceCents")) / 100D, 0D, 0D, CDec(line("totalCents")) / 100D, "", 0D, CStr(line("category")), ""}
                    If takeaway Then grid.Rows.Add(values) Else grid.Rows.Add(values.Concat(New Object() {"New"}).ToArray())
                Next
                owner.txtNotes.Text = OnlineStore.Marker(id) & " " & CStr(order("reference")) & " | " & CStr(order("customer")("name")) & " " & CStr(order("customer")("phone")) & Environment.NewLine & CStr(order("notes"))
                If takeaway Then
                    owner.lblBalance1.Text = owner.GrandTotal_Food2().ToString()
                    owner.Calc1()
                    owner.fillCurrencyTA()
                Else
                    owner.lblBalance.Text = owner.GrandTotal_Food().ToString()
                End If
                owner.CalcItemsAndQty()
                Dim nativeId = If(takeaway, Integer.Parse(owner.txtBillID1.Text), Integer.Parse(owner.txtTicketID.Text))
                OnlineStore.SetLoadedId(connection, id, token, activeType, nativeId)
                active = order : activeId = id
            End Using
        End Sub
        Public Sub ReturnCartToInbox()
            If active Is Nothing Then Throw New InvalidOperationException("There is no loaded online cart in this window.")
            Using connection = OnlineStore.OpenConnection()
                OnlineStore.ReleaseClaim(connection, activeId, token)
            End Using
            If activeType = "TA" Then owner.Reset2() Else owner.Reset(True)
            active = Nothing
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            disposed = True : timer.Dispose()
        End Sub
    End Class
End Namespace
