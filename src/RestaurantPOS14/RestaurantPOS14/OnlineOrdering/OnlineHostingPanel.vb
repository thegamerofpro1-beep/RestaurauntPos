Option Strict On
Imports System
Imports System.Diagnostics
Imports System.Drawing
Imports System.Linq
Imports System.Net.Mail
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OnlineHostingPanel
        Inherits UserControl
        Private ReadOnly permission As Func(Of Boolean)
        Private ReadOnly email As New TextBox With {.Width = 510, .Name = "NgrokAccountEmail"}
        Private ReadOnly token As New TextBox With {.Width = 510, .Name = "NgrokAuthtoken", .UseSystemPasswordChar = True}
        Private ReadOnly port As New NumericUpDown With {.Minimum = 1024, .Maximum = 65535, .Value = 8080, .Width = 110}
        Private ReadOnly autoStart As New CheckBox With {.Text = "Start automatically after I log in to Online POS", .AutoSize = True}
        Private ReadOnly autoSendKot As New CheckBox With {.Text = "Immediately send placed orders to POS, print KOT bills, and display table", .AutoSize = True, .Name = "AutoSendAndPrintKot"}
        Private ReadOnly local As New TextBox With {.Width = 510, .Height = 54, .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Name = "LocalOrderingAddresses"}
        Private ReadOnly preferredLocal As New ComboBox With {.Width = 510, .DropDownStyle = ComboBoxStyle.DropDownList, .Name = "PreferredLocalAddress"}
        Private ReadOnly internet As New TextBox With {.Width = 510, .ReadOnly = True, .Name = "PublicOrderingAddress"}
        Private ReadOnly status As New Label With {.Width = 510, .Height = 65, .Name = "OrderingHostingStatus"}
        Private ReadOnly actions As New FlowLayoutPanel With {.Width = 530, .Height = 40}
        Private ReadOnly timer As New Windows.Forms.Timer With {.Interval = 2000}
        Private busy As Boolean
        Private failure As String = ""
        Public Sub New(canConfigure As Func(Of Boolean))
            permission = canConfigure : Dock = DockStyle.Fill : AutoScroll = True
            Dim panel As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .Padding = New Padding(14)}
            panel.Controls.Add(New Label With {.Text = "Customer ordering website", .AutoSize = True})
            panel.Controls.Add(New Label With {.Text = "Local: restaurant Wi-Fi. Public: any network through ngrok. Keep this PC and Online POS running.", .Width = 510, .Height = 35})
            AddField(panel, "ngrok account email", email)
            Dim account As New LinkLabel With {.Text = "Sign in / create ngrok account and get your authtoken", .AutoSize = True}
            AddHandler account.LinkClicked, Sub() OpenAddress("https://dashboard.ngrok.com/get-started/your-authtoken")
            panel.Controls.Add(account)
            AddField(panel, "ngrok authtoken (stored protected on this PC)", token)
            panel.Controls.Add(New Label With {.Text = "Email alone cannot sign in. Paste the token from ngrok. Free accounts may show a visitor notice and have usage limits.", .Width = 510, .Height = 36})
            AddField(panel, "Local website port", port) : panel.Controls.Add(autoStart) : panel.Controls.Add(autoSendKot)
            AddAction("Start local only", False) : AddAction("Start public + local", True) : AddAction("Stop website", Nothing)
            panel.Controls.Add(actions) : panel.Controls.Add(status)
            AddField(panel, "Local addresses — restaurant Wi-Fi", local)
            AddField(panel, "Selected Wi-Fi address for Open / Copy / Local QR", preferredLocal)
            AddAddressActions(panel, True)
            AddField(panel, "Public address — internet", internet)
            AddAddressActions(panel, False)
            panel.Controls.Add(New Label With {.Text = "For Wi-Fi access allow the ordering service on Private networks if Windows asks. Guest Wi-Fi isolation may block local access. No router port forwarding is needed for ngrok.", .Width = 510, .Height = 45})
            Controls.Add(panel)
            AddHandler Load, Sub()
                                 Dim settings = SettingsHost.Current.OnlineOrders.Hosting
                                 email.Text = settings.AccountEmail : token.Text = settings.NgrokToken
                                 port.Value = Math.Max(port.Minimum, Math.Min(port.Maximum, settings.Port)) : autoStart.Checked = settings.AutoStart
                                 autoSendKot.Checked = settings.AutoSendAndPrintKot
                                 autoSendKot.Enabled = permission()
                                 actions.Enabled = permission() : RefreshState() : timer.Start()
                             End Sub
            AddHandler autoSendKot.Click, Sub()
                                              If Not permission() Then
                                                  autoSendKot.Checked = SettingsHost.Current.OnlineOrders.Hosting.AutoSendAndPrintKot
                                                  Return
                                              End If
                                              Try
                                                  OnlineSettingsWriter.Save(New JObject From {{"OnlineOrders", New JObject From {{"Hosting", New JObject From {{"AutoSendAndPrintKot", autoSendKot.Checked}}}}}})
                                                  OnlineHostingManager.RefreshPollInterval()
                                                  status.Text = If(autoSendKot.Checked, "Auto-send to POS and KOT printing enabled.", "Auto-send disabled. Orders will wait in the Online orders inbox.")
                                              Catch ex As Exception
                                                  failure = ex.Message : status.Text = failure
                                              End Try
                                          End Sub
            AddHandler timer.Tick, Sub() RefreshState()
        End Sub
        Private Shared Sub AddField(panel As FlowLayoutPanel, caption As String, control As Control)
            panel.Controls.Add(New Label With {.Text = caption, .AutoSize = True, .Margin = New Padding(3, 8, 3, 2)}) : panel.Controls.Add(control)
        End Sub
        Private Sub RefreshState()
            local.Text = OnlineHostingManager.LocalAddressesText : internet.Text = OnlineHostingManager.PublicAddress
            Dim candidates = OnlineHostingManager.DetectedLocalAddresses
            Dim existing = preferredLocal.Items.Cast(Of Object)().Select(Function(x) Convert.ToString(x)).ToArray()
            If Not candidates.SequenceEqual(existing) Then
                Dim previous = Convert.ToString(preferredLocal.SelectedItem)
                preferredLocal.Items.Clear()
                For Each addr In candidates
                    preferredLocal.Items.Add(addr)
                Next
                If Not String.IsNullOrEmpty(previous) AndAlso preferredLocal.Items.Contains(previous) Then
                    preferredLocal.SelectedItem = previous
                ElseIf preferredLocal.Items.Count > 0 Then
                    preferredLocal.SelectedIndex = 0
                End If
            End If
            If Not busy Then status.Text = If(failure <> "", failure, OnlineHostingManager.Status)
        End Sub
        Private Sub SavePreferences(publicInternet As Boolean)
            If OnlineHostingManager.IsRunning AndAlso CInt(port.Value) <> SettingsHost.Current.OnlineOrders.Hosting.Port Then
                Throw New InvalidOperationException("Stop the website before changing its local port.")
            End If
            If publicInternet Then
                Dim address As MailAddress
                Try
                    address = New MailAddress(email.Text.Trim())
                Catch ex As FormatException
                    Throw New InvalidOperationException("Enter your ngrok account email.")
                End Try
                If address.Address <> email.Text.Trim() Then Throw New InvalidOperationException("Enter an email without a display name.")
                If Not System.Text.RegularExpressions.Regex.IsMatch(token.Text.Trim(), "^[A-Za-z0-9_-]{20,512}$") Then Throw New InvalidOperationException("Paste the authtoken from your ngrok dashboard.")
            End If
            If Not String.IsNullOrWhiteSpace(token.Text) Then SettingsHost.SecretStore.SetSecret(SettingsHost.Current.OnlineOrders.Hosting.NgrokTokenSecretKey, token.Text.Trim())
            OnlineSettingsWriter.Save(New JObject From {{"OnlineOrders", New JObject From {{"Hosting", New JObject From {{"AccountEmail", email.Text.Trim()}, {"Port", CInt(port.Value)}, {"AutoStart", autoStart.Checked}, {"AutoSendAndPrintKot", autoSendKot.Checked}}}}}})
        End Sub
        Private Sub AddAction(caption As String, publicInternet As Boolean?)
            Dim button As New Button With {.Text = caption, .AutoSize = True, .Height = 30}
            AddHandler button.Click, Async Sub()
                                         If busy Then Return
                                         busy = True : failure = "" : actions.Enabled = False : status.Text = "Please wait…"
                                         Try
                                             If Not permission() Then Throw New InvalidOperationException("Your login does not have Settings save permission.")
                                             If publicInternet.HasValue Then
                                                 SavePreferences(publicInternet.Value)
                                                 Await Task.Run(Function() OnlineHostingManager.StartWebsite(publicInternet.Value))
                                             Else
                                                 Await Task.Run(Function() OnlineHostingManager.StopAll())
                                             End If
                                             status.Text = OnlineHostingManager.Status
                                         Catch ex As Exception
                                             failure = ex.Message : status.Text = failure
                                         Finally
                                             busy = False
                                             If Not IsDisposed Then actions.Enabled = permission()
                                             local.Text = OnlineHostingManager.LocalAddressesText : internet.Text = OnlineHostingManager.PublicAddress
                                         End Try
                                     End Sub
            actions.Controls.Add(button)
        End Sub
        Private Sub AddAddressActions(panel As FlowLayoutPanel, localScope As Boolean)
            Dim row As New FlowLayoutPanel With {.Width = 520, .Height = 36}
            For Each caption In New String() {"Open", "Copy address", "View / print QR codes"}
                Dim actionName = caption, button As New Button With {.Text = caption, .AutoSize = True}
                AddHandler button.Click, Async Sub()
                                             Try
                                                 Dim selectedLocal = Convert.ToString(preferredLocal.SelectedItem)
                                                 Dim address = If(localScope, If(Not String.IsNullOrWhiteSpace(selectedLocal), selectedLocal, If(OnlineHostingManager.LocalAddress, OnlineHostingManager.LocalAddressesText.Split({Environment.NewLine}, StringSplitOptions.None)(0))), internet.Text)
                                                 If Not OnlineHostingManager.IsRunning OrElse String.IsNullOrWhiteSpace(address) Then Throw New InvalidOperationException("Start this website address first.")
                                                 If actionName = "Open" Then
                                                     OpenAddress(address)
                                                 ElseIf actionName = "Copy address" Then
                                                     Clipboard.SetText(address)
                                                 Else
                                                     Dim settings = SettingsHost.Current.OnlineOrders
                                                     Using client As New OnlineClient(settings.BaseUrl, settings.ApiKey)
                                                         Dim qrPath = If(localScope, "api/pos/qr-links?scope=local&origin=" & Uri.EscapeDataString(address), "api/pos/qr-links")
                                                         Dim result = Await client.Send(qrPath, Nothing, "GET")
                                                         Using dialog As New OnlineQrForm(DirectCast(result("links"), JArray))
                                                             dialog.ShowDialog(Me)
                                                         End Using
                                                     End Using
                                                 End If
                                             Catch ex As Exception
                                                 failure = ex.Message : status.Text = failure
                                             End Try
                                         End Sub
                row.Controls.Add(button)
            Next
            panel.Controls.Add(row)
        End Sub
        Private Shared Sub OpenAddress(address As String)
            ' LAN addresses come only from our enumerated private adapters; this
            ' action opens the browser, never sends a POS key over LAN HTTP.
            Dim uri As New Uri(address)
            If uri.Scheme <> "https" AndAlso uri.Scheme <> "http" Then Throw New InvalidOperationException("Invalid website address.")
            Process.Start(New ProcessStartInfo(address) With {.UseShellExecute = True})
        End Sub
        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then timer.Dispose()
            MyBase.Dispose(disposing)
        End Sub
    End Class
End Namespace
