Option Strict On
Imports System
Imports System.Data
Imports System.Threading
Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    ' Shared by Front Office and the app-wide managed website worker. One network
    ' delivery at a time; claims and financial saves stay in the cashier window.
    Public NotInheritable Class OnlineOrderSync
        Private Shared ReadOnly Gate As New SemaphoreSlim(1, 1)
        Private Shared lastMenu As String = ""
        Public Shared Sub Invalidate()
            lastMenu = ""
        End Sub
        Public Shared Async Function RunOnce() As Task
            If Not ProductEdition.SupportsOnlineOrdering OrElse Not Await Gate.WaitAsync(0).ConfigureAwait(False) Then Return
            Try
                Dim settings = SettingsHost.Current
                If Not settings.Features.OnlineOrders OrElse String.IsNullOrWhiteSpace(settings.OnlineOrders.BaseUrl) Then Return
                Using connection = OnlineStore.OpenConnection(), client As New OnlineClient(settings.OnlineOrders.BaseUrl, settings.OnlineOrders.ApiKey)
                    OnlineStore.EnsureSchema(connection)
                    OnlineStore.Reconcile(connection)
                    Dim menu = OnlineMenu.Read(connection), version = client.Origin & ":" & CStr(menu("version"))
                    If version <> lastMenu Then
                        Await client.Send("api/pos/menu", menu, "PUT").ConfigureAwait(False) : lastMenu = version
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
                End Using
            Finally
                Gate.Release()
            End Try
        End Function
    End Class
End Namespace
