Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Data
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    ' Shared by Front Office and the app-wide managed website worker. One network
    ' delivery at a time; claims and financial saves stay in the cashier window
    ' unless AutoSendAndPrintKot is explicitly enabled in Advanced Settings.
    Public NotInheritable Class OnlineOrderSync
        Private Shared ReadOnly Gate As New SemaphoreSlim(1, 1)
        Private Shared lastMenu As String = ""
        Private Shared lastStaff As String = ""
        Public Shared Sub Invalidate()
            lastMenu = ""
            lastStaff = ""
        End Sub
        Public Shared Async Function RunOnce() As Task
            If Not ProductEdition.SupportsOnlineOrdering OrElse Not Await Gate.WaitAsync(0).ConfigureAwait(False) Then Return
            Try
                Dim settings = SettingsHost.Current
                If Not settings.Features.OnlineOrders OrElse String.IsNullOrWhiteSpace(settings.OnlineOrders.BaseUrl) Then Return
                Using connection = OnlineStore.OpenConnection(), client As New OnlineClient(settings.OnlineOrders.BaseUrl, settings.OnlineOrders.ApiKey)
                    OnlineStore.EnsureSchema(connection)
                    OnlineStore.Reconcile(connection)
                    Dim images As Dictionary(Of String, Byte()) = Nothing
                    Dim menu = OnlineMenu.ReadWithAssets(connection, images)
                    Dim version = client.Origin & ":" & CStr(menu("version"))
                    Dim staffJson = menu("staff").ToString(Newtonsoft.Json.Formatting.None)
                    Dim staffDigest = client.Origin & ":" & OnlineMenu.StableId(staffJson)

                    If version <> lastMenu Then
                        If images IsNot Nothing AndAlso images.Count > 0 Then
                            Try
                                Dim hashes As New JArray(images.Keys)
                                Dim missingResp = Await client.Send("api/pos/images/missing", New JObject From {{"hashes", hashes}}).ConfigureAwait(False)
                                Dim missing = TryCast(missingResp("missing"), JArray)
                                If missing IsNot Nothing Then
                                    For Each h In missing
                                        Dim key = CStr(h)
                                        Dim bytes As Byte() = Nothing
                                        If images.TryGetValue(key, bytes) Then
                                            Await client.UploadImage(key, bytes).ConfigureAwait(False)
                                        End If
                                    Next
                                End If
                            Catch ex As Exception
                                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online menu image upload", ex)
                            End Try
                        End If
                        Await client.Send("api/pos/menu", menu, "PUT").ConfigureAwait(False)
                        lastMenu = version
                        lastStaff = staffDigest
                    End If

                    Dim pollBody As New JObject From {{"tableStatuses", menu("tableStatuses")}}
                    If staffDigest <> lastStaff Then
                        pollBody("staff") = menu("staff")
                    End If
                    Dim response = Await client.Send("api/pos/poll", pollBody).ConfigureAwait(False)
                    lastStaff = staffDigest

                    Dim ids = OnlineStore.Receive(connection, client.Origin, response)
                    If ids.Count > 0 Then Await client.Send("api/pos/ack", New JObject From {{"ids", ids}}).ConfigureAwait(False)

                    ' If Advanced Settings > Auto-send & print KOT is enabled, immediately commit & print new orders.
                    If settings.OnlineOrders.Hosting IsNot Nothing AndAlso settings.OnlineOrders.Hosting.AutoSendAndPrintKot Then
                        Dim dispatched = OnlineAutoDispatcher.ProcessNewOrders(connection)
                        If dispatched.Count > 0 Then
                            ' Push refreshed table statuses immediately so waiters see occupied tables right away.
                            Try
                                Dim updatedTables = OnlineMenu.ReadTableStatuses(connection)
                                Await client.Send("api/pos/poll", New JObject From {{"tableStatuses", updatedTables}}).ConfigureAwait(False)
                            Catch ex As Exception
                                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online post-dispatch table refresh", ex)
                            End Try
                        End If
                    End If

                    For Each row As DataRow In OnlineStore.PendingStatuses(connection, client.Origin).Rows
                        Dim desired = CStr(row("DesiredStatus")), remote = CStr(row("RemoteStatus")), id = DirectCast(row("OrderId"), Guid)
                        Try
                            If remote = "Pending" AndAlso desired <> "Rejected" Then
                                Await client.Send("api/pos/orders/" & id.ToString() & "/status", New JObject From {{"status", "Accepted"}}).ConfigureAwait(False)
                                OnlineStore.MarkSynced(connection, id, "Accepted")
                            End If
                            If desired <> "Accepted" OrElse remote <> "Pending" Then
                                Await client.Send("api/pos/orders/" & id.ToString() & "/status", New JObject From {{"status", desired}, {"reason", CStr(row("Reason"))}}).ConfigureAwait(False)
                                OnlineStore.MarkSynced(connection, id, desired)
                            End If
                        Catch ex As InvalidOperationException
                            ' Do not head-of-line block newer orders if one historical order is missing/rejected on server.
                            If ex.Message.Contains(" 404.") OrElse ex.Message.Contains(" 409.") Then
                                OnlineStore.MarkSynced(connection, id, desired)
                            End If
                            Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online order status sync " & id.ToString(), ex)
                        End Try
                    Next
                End Using
            Finally
                Gate.Release()
            End Try
        End Function
    End Class
End Namespace
