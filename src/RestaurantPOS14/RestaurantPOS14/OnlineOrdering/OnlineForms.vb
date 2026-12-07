Option Strict On
Imports System
Imports System.Data
Imports System.Drawing
Imports System.IO
Imports System.Text
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    Friend NotInheritable Class OnlineInboxForm
        Inherits Form
        Private ReadOnly host As OnlineOrderHost
        Private ReadOnly pos As frmPOS
        Private ReadOnly grid As New DataGridView With {.Dock = DockStyle.Fill, .ReadOnly = True, .AllowUserToAddRows = False, .AllowUserToDeleteRows = False, .SelectionMode = DataGridViewSelectionMode.FullRowSelect, .MultiSelect = False, .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill}
        Private ReadOnly detail As New TextBox With {.Dock = DockStyle.Bottom, .Height = 145, .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical}
        Private ReadOnly status As New Label With {.Dock = DockStyle.Top, .Height = 45, .Padding = New Padding(10)}
        Public Sub New(value As OnlineOrderHost, owner As frmPOS)
            host = value : pos = owner
            Text = "Online orders" : Width = 1100 : Height = 720 : MinimumSize = New Size(850, 600) : StartPosition = FormStartPosition.CenterParent
            Dim actions As New FlowLayoutPanel With {.Dock = DockStyle.Top, .Height = 85, .Padding = New Padding(7), .AutoScroll = True}
            AddAction(actions, "Refresh", Sub() RefreshOrders())
            AddAction(actions, "Load / resume in POS", Sub()
                Dim row = Selected()
                If CStr(row("State")) = "Loading" AndAlso MessageBox.Show(Me, "Resume only after closing the other online cart. An active cart cannot be taken over. Continue?", "Resume online order", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
                host.LoadOrder(DirectCast(row("OrderId"), Guid), CStr(row("State")) = "Loading")
                MessageBox.Show(Me, "The order is loaded. Use the normal Send Order or Save & Print button. It remains pending online until the POS record is saved.", "Online order")
                Close()
            End Sub)
            AddAction(actions, "Return loaded cart", Sub()
                If MessageBox.Show(Me, "Return the unsaved online cart to the inbox?", "Return online order", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
                host.ReturnCartToInbox() : RefreshOrders()
            End Sub)
            AddAction(actions, "Reject new order", Sub()
                Dim reason = Microsoft.VisualBasic.Interaction.InputBox("Reason shown to the customer", "Reject online order")
                If String.IsNullOrWhiteSpace(reason) Then Return
                Using connection = OnlineStore.OpenConnection()
                    OnlineStore.Reject(connection, DirectCast(Selected()("OrderId"), Guid), reason)
                End Using
                host.Wake() : RefreshOrders()
            End Sub)
            For Each stage In New String() {"Preparing", "Ready", "Completed"}
                Dim captured = stage
                AddAction(actions, stage, Sub()
                    Using connection = OnlineStore.OpenConnection()
                        OnlineStore.Progress(connection, DirectCast(Selected()("OrderId"), Guid), captured)
                    End Using
                    host.Wake() : RefreshOrders()
                End Sub)
            Next
            Dim settings = AddAction(actions, "Website connection / QR", Sub()
                Using dialog As New OnlineConnectionForm(host)
                    dialog.ShowDialog(Me)
                End Using
                RefreshOrders()
            End Sub)
            settings.Enabled = pos.lblUserType.Text = "Admin" OrElse pos.lblUserType.Text = "Super Admin"
            Controls.Add(grid) : Controls.Add(detail) : Controls.Add(actions) : Controls.Add(status)
            AddHandler Shown, Sub() RefreshOrders()
            AddHandler grid.SelectionChanged, Sub()
                If grid.SelectedRows.Count = 0 Then Return
                Dim row = DirectCast(grid.SelectedRows(0).DataBoundItem, DataRowView).Row
                Dim order = JObject.Parse(CStr(row("Payload"))), lines As New StringBuilder()
                Dim waiterName = CStr(order("waiter")?("name"))
                lines.AppendLine(CStr(order("reference")) & " · " & CStr(order("mode")) & " " & CStr(order("table")) & If(String.IsNullOrWhiteSpace(waiterName), "", " · Waiter: " & waiterName))
                lines.AppendLine(CStr(order("customer")("name")) & " · " & CStr(order("customer")("phone")))
                For Each item As JObject In DirectCast(order("quote")("lines"), JArray)
                    lines.AppendLine(CInt(item("quantity")).ToString() & " × " & CStr(item("name")) & "   RM " & (CDec(item("totalCents")) / 100D).ToString("N2"))
                    Dim mods = TryCast(item("modifiers"), JArray)
                    If mods IsNot Nothing Then
                        For Each m As JObject In mods
                            lines.AppendLine("   + " & CStr(m("name")) & " ×" & CInt(m("quantity")).ToString())
                        Next
                    End If
                    Dim itemNote = CStr(item("note"))
                    If Not String.IsNullOrWhiteSpace(itemNote) Then lines.AppendLine("   Note: " & itemNote)
                Next
                If Not String.IsNullOrWhiteSpace(CStr(order("notes"))) Then lines.AppendLine("Kitchen note: " & CStr(order("notes")))
                lines.AppendLine("POS record: " & Convert.ToString(row("LegacyNumber")) & " · Kitchen status: " & Convert.ToString(row("DesiredStatus")) & " · Website: " & Convert.ToString(row("RemoteStatus")))
                detail.Text = lines.ToString()
            End Sub
        End Sub
        Private Function AddAction(panel As FlowLayoutPanel, caption As String, action As Action) As Button
            Dim button As New Button With {.Text = caption, .AutoSize = True, .Height = 31}
            AddHandler button.Click, Sub()
                Try
                    action()
                Catch ex As Exception
                    MessageBox.Show(Me, ex.Message, "Online orders", MessageBoxButtons.OK, MessageBoxIcon.Information)
                End Try
            End Sub
            panel.Controls.Add(button) : Return button
        End Function
        Private Function Selected() As DataRow
            If grid.SelectedRows.Count = 0 Then Throw New InvalidOperationException("Select an online order first.")
            Return DirectCast(grid.SelectedRows(0).DataBoundItem, DataRowView).Row
        End Function
        Private Sub RefreshOrders()
            Using connection = OnlineStore.OpenConnection()
                OnlineStore.Reconcile(connection)
                grid.DataSource = OnlineStore.ListOrders(connection)
            End Using
            For Each columnName As String In New String() {"OrderId", "Payload", "DesiredStatus", "RemoteStatus"}
                grid.Columns(columnName).Visible = False
            Next
            status.Text = host.ConnectionStatus & " · Load orders into the POS, then save through the normal billing workflow."
        End Sub
    End Class

    Friend NotInheritable Class OnlineConnectionForm
        Inherits Form
        Private ReadOnly address As New TextBox With {.Width = 460}
        Private ReadOnly key As New TextBox With {.Width = 460, .UseSystemPasswordChar = True}
        Private ReadOnly receiveOrders As New CheckBox With {.Text = "Receive online orders", .AutoSize = True}
        Private ReadOnly result As New Label With {.AutoSize = False, .Width = 500, .Height = 65}
        Public Sub New(host As OnlineOrderHost)
            Text = "Online ordering website" : Width = 570 : Height = 420 : StartPosition = FormStartPosition.CenterParent : FormBorderStyle = FormBorderStyle.FixedDialog : MaximizeBox = False
            Dim panel As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .Padding = New Padding(20)}
            panel.Controls.Add(New Label With {.Text = "Website address (HTTPS)", .AutoSize = True}) : panel.Controls.Add(address)
            panel.Controls.Add(New Label With {.Text = "POS connection key", .AutoSize = True}) : panel.Controls.Add(key) : panel.Controls.Add(receiveOrders)
            Dim save As New Button With {.Text = "Test, save and publish menu", .AutoSize = True, .Height = 35}
            Dim qr As New Button With {.Text = "View / print QR codes", .AutoSize = True, .Height = 35}
            panel.Controls.Add(save) : panel.Controls.Add(qr) : panel.Controls.Add(result) : Controls.Add(panel)
            address.Text = SettingsHost.Current.OnlineOrders.BaseUrl : key.Text = SettingsHost.Current.OnlineOrders.ApiKey : receiveOrders.Checked = SettingsHost.Current.Features.OnlineOrders
            AddHandler save.Click, Async Sub()
                save.Enabled = False : result.Text = "Checking the website and publishing the current menu…"
                Try
                    If OnlineHostingManager.IsRunning Then Throw New InvalidOperationException("Manage the running local website in Advanced Settings > Online ordering. Stop it there before switching servers.")
                    Using client As New OnlineClient(address.Text.Trim(), key.Text.Trim())
                        Dim menu As JObject
                        Using connection = OnlineStore.OpenConnection()
                            OnlineStore.EnsureSchema(connection) : menu = OnlineMenu.Read(connection)
                        End Using
                        Await client.Send("api/pos/menu", menu, "PUT")
                        SaveSettings(client.Origin, key.Text.Trim(), receiveOrders.Checked)
                    End Using
                    host.Wake() : result.Text = "Website connected. Menu published. Keep the Online POS open to receive orders."
                Catch ex As Exception
                    result.Text = ex.Message
                Finally
                    save.Enabled = True
                End Try
            End Sub
            AddHandler qr.Click, Async Sub()
                qr.Enabled = False
                Try
                    Using client As New OnlineClient(address.Text.Trim(), key.Text.Trim())
                        Dim response = Await client.Send("api/pos/qr-links", Nothing, "GET")
                        Using dialog As New OnlineQrForm(DirectCast(response("links"), JArray))
                            dialog.ShowDialog(Me)
                        End Using
                    End Using
                Catch ex As Exception
                    result.Text = ex.Message
                Finally
                    qr.Enabled = True
                End Try
            End Sub
        End Sub
        Private Shared Sub SaveSettings(origin As String, secret As String, enabled As Boolean)
            If OnlineHostingManager.IsRunning Then Throw New InvalidOperationException("The local website connection is managed in Back Office > Advanced Settings > Online ordering. Stop it there before switching to an external server.")
            SettingsHost.SecretStore.SetSecret(SettingsHost.Current.OnlineOrders.ApiKeySecretKey, secret)
            OnlineSettingsWriter.Save(New JObject From {{"OnlineOrders", New JObject From {{"BaseUrl", origin}}}, {"Features", New JObject From {{"OnlineOrders", enabled}}}})
        End Sub
    End Class

    Friend NotInheritable Class OnlineQrForm
        Inherits Form
        Private ReadOnly picture As New PictureBox With {.Dock = DockStyle.Fill, .SizeMode = PictureBoxSizeMode.Zoom, .BackColor = Color.White}
        Public Sub New(links As JArray)
            Text = "Customer ordering QR codes" : Width = 520 : Height = 600 : StartPosition = FormStartPosition.CenterParent
            Dim choice As New ComboBox With {.Dock = DockStyle.Top, .DropDownStyle = ComboBoxStyle.DropDownList}
            Dim link As New TextBox With {.Dock = DockStyle.Bottom, .ReadOnly = True, .Multiline = True, .Height = 70}
            Dim actions As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .Height = 45}
            Dim copy As New Button With {.Text = "Copy link", .AutoSize = True}, print As New Button With {.Text = "Print QR", .AutoSize = True}
            actions.Controls.Add(copy) : actions.Controls.Add(print)
            For Each item As JObject In links
                choice.Items.Add(If(String.IsNullOrWhiteSpace(CStr(item("table"))), "General menu / pick up", "Table " & CStr(item("table"))))
            Next
            AddHandler choice.SelectedIndexChanged, Sub()
                link.Text = CStr(links(choice.SelectedIndex)("url"))
                Dim encoder As New MessagingToolkit.QRCode.Codec.QRCodeEncoder()
                Dim image = encoder.Encode(link.Text), previous = picture.Image
                picture.Image = image
                If previous IsNot Nothing Then previous.Dispose()
            End Sub
            AddHandler copy.Click, Sub()
                Try
                    Clipboard.SetText(link.Text)
                Catch ex As Runtime.InteropServices.ExternalException
                    MessageBox.Show(Me, "The clipboard is busy. Select and copy the link manually.")
                End Try
            End Sub
            AddHandler print.Click, Sub()
                Try
                    Using document As New Drawing.Printing.PrintDocument(), dialog As New PrintDialog With {.Document = document, .UseEXDialog = True}
                        AddHandler document.PrintPage, Sub(sender, args)
                            Dim size = Math.Min(args.MarginBounds.Width, args.MarginBounds.Height - 60)
                            If size < 30 Then Throw New InvalidOperationException("The selected printer's page margins leave no room for the QR code.")
                            args.Graphics.DrawImage(picture.Image, New Rectangle(args.MarginBounds.Left, args.MarginBounds.Top, size, size))
                            args.Graphics.DrawString(Convert.ToString(choice.SelectedItem), SystemFonts.DefaultFont, Brushes.Black, CSng(args.MarginBounds.Left), CSng(args.MarginBounds.Top + size + 10))
                        End Sub
                        If dialog.ShowDialog(Me) = DialogResult.OK Then document.Print()
                    End Using
                Catch ex As Exception
                    MessageBox.Show(Me, ex.Message, "Print QR", MessageBoxButtons.OK, MessageBoxIcon.Information)
                End Try
            End Sub
            Controls.Add(picture) : Controls.Add(choice) : Controls.Add(link) : Controls.Add(actions)
            If choice.Items.Count > 0 Then choice.SelectedIndex = 0
        End Sub
        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing AndAlso picture.Image IsNot Nothing Then
                Dim image = picture.Image : picture.Image = Nothing : image.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class
End Namespace
