Option Strict On
Imports System
Imports System.Data
Imports System.Data.SqlClient
Imports System.Collections.Generic
Imports System.Linq
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OnlineStore
        Private Sub New()
        End Sub
        Public Shared Function OpenConnection() As SqlConnection
            Dim connection As New SqlConnection(SettingsHost.Current.Database.ConnectionString)
            connection.Open()
            Return connection
        End Function
        Public Shared Sub EnsureSchema(connection As SqlConnection)
            If Not ProductEdition.SupportsOnlineOrdering Then Throw New InvalidOperationException("Online ordering requires the Online edition.")
            Using transaction = connection.BeginTransaction()
                Using command As New SqlCommand("DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=N'HitechOnlineOrders.Schema.v1',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000; IF @r<0 RAISERROR('Online order setup is busy.',16,1); ELSE IF OBJECT_ID(N'dbo.HitechOnlineOrders',N'U') IS NULL CREATE TABLE dbo.HitechOnlineOrders(OrderId uniqueidentifier NOT NULL PRIMARY KEY,MerchantId uniqueidentifier NOT NULL,Origin nvarchar(400) NOT NULL,Reference nvarchar(30) NOT NULL,Payload nvarchar(max) NOT NULL,State nvarchar(20) NOT NULL DEFAULT N'New',ReceivedUtc datetime NOT NULL DEFAULT GETUTCDATE(),ClaimToken uniqueidentifier NULL,ClaimUser nvarchar(100) NULL,ClaimHeartbeatUtc datetime NULL,LegacyType nvarchar(5) NULL,LegacyId int NULL,LegacyNumber nvarchar(30) NULL,DesiredStatus nvarchar(20) NOT NULL DEFAULT N'Pending',RemoteStatus nvarchar(20) NOT NULL DEFAULT N'Pending',Reason nvarchar(250) NOT NULL DEFAULT N'');", connection, transaction)
                    command.CommandTimeout = 30
                    command.ExecuteNonQuery()
                End Using
                Using command As New SqlCommand("SELECT COL_LENGTH(N'dbo.HitechOnlineOrders',N'ClaimToken')", connection, transaction)
                    If Convert.IsDBNull(command.ExecuteScalar()) Then Throw New InvalidOperationException("The online-order table has an incompatible schema. No existing table was replaced.")
                End Using
                transaction.Commit()
            End Using
        End Sub
        Public Shared Function Receive(connection As SqlConnection, origin As String, response As JObject) As JArray
            Dim merchant = Guid.Parse(CStr(response("merchantId"))), acknowledgements As New JArray()
            Dim orders = DirectCast(response("orders"), JArray)
            If orders.Count > 100 Then Throw New InvalidOperationException("Too many orders in one delivery.")
            Using transaction = connection.BeginTransaction(IsolationLevel.Serializable)
                For Each order As JObject In orders
                    Dim id = Guid.Parse(CStr(order("id")))
                    If Guid.Parse(CStr(order("merchantId"))) <> merchant Then Throw New InvalidOperationException("Order restaurant identity does not match.")
                    Dim payload = order.ToString(Formatting.None)
                    If payload.Length > 200000 Then Throw New InvalidOperationException("An online order is too large.")
                    Using command As New SqlCommand("SELECT Payload,Origin,MerchantId FROM dbo.HitechOnlineOrders WITH(UPDLOCK,HOLDLOCK) WHERE OrderId=@id", connection, transaction)
                        command.Parameters.AddWithValue("@id", id)
                        Using reader = command.ExecuteReader()
                            If reader.Read() Then
                                If DirectCast(reader(2), Guid) <> merchant OrElse Not JToken.DeepEquals(JObject.Parse(CStr(reader(0))), order) Then Throw New InvalidOperationException("An existing online order was delivered with different contents. Nothing was replaced.")
                                acknowledgements.Add(id.ToString())
                                Continue For
                            End If
                        End Using
                    End Using
                    Using command As New SqlCommand("INSERT dbo.HitechOnlineOrders(OrderId,MerchantId,Origin,Reference,Payload) VALUES(@id,@merchant,@origin,@reference,@payload)", connection, transaction)
                        command.Parameters.AddWithValue("@id", id) : command.Parameters.AddWithValue("@merchant", merchant)
                        command.Parameters.AddWithValue("@origin", origin) : command.Parameters.AddWithValue("@reference", CStr(order("reference"))) : command.Parameters.AddWithValue("@payload", payload)
                        command.ExecuteNonQuery()
                    End Using
                    acknowledgements.Add(id.ToString())
                Next
                ' Address/port changes retain the same server identity and queue.
                ' Refresh only inbox delivery metadata, never native sales records.
                Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET Origin=@origin WHERE MerchantId=@merchant AND Origin<>@origin", connection, transaction)
                    command.Parameters.AddWithValue("@origin", origin) : command.Parameters.AddWithValue("@merchant", merchant) : command.ExecuteNonQuery()
                End Using
                transaction.Commit()
            End Using
            Return acknowledgements
        End Function
        Public Shared Function ListOrders(connection As SqlConnection) As DataTable
            Dim table As New DataTable()
            Using command As New SqlCommand("SELECT TOP(200) OrderId,Reference,State,ReceivedUtc,LegacyNumber,Payload,DesiredStatus,RemoteStatus FROM dbo.HitechOnlineOrders ORDER BY CASE WHEN State IN('New','Loading') THEN 0 ELSE 1 END,ReceivedUtc DESC", connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    table.Load(reader)
                End Using
            End Using
            table.Columns.Add("Customer", GetType(String)) : table.Columns.Add("Mode", GetType(String)) : table.Columns.Add("Total", GetType(String)) : table.Columns.Add("KitchenStatus", GetType(String))
            For Each row As DataRow In table.Rows
                Dim order = JObject.Parse(CStr(row("Payload")))
                Dim waiterName = CStr(order("waiter")?("name"))
                Dim custName = CStr(order("customer")("name"))
                row("Customer") = If(String.IsNullOrWhiteSpace(waiterName), custName, custName & " [Waiter: " & waiterName & "]")
                row("Mode") = If(CStr(order("mode")) = "dinein", "Table " & CStr(order("table")), CStr(order("mode")))
                row("Total") = "RM " & (CDec(order("quote")("grandTotalCents")) / 100D).ToString("N2")
                row("KitchenStatus") = Convert.ToString(row("DesiredStatus"))
            Next
            Return table
        End Function
        Private Shared Function FindNativeRecordByMarker(connection As SqlConnection, transaction As SqlTransaction, kind As String, id As Guid, ByRef foundId As Integer, ByRef nativeNumber As String, ByRef nativeStatus As String) As Boolean
            Dim table = If(kind = "TA", "RestaurantPOS_BillingInfoTA", "RestaurantPOS_OrderInfoKOT")
            Dim note = If(kind = "TA", "BillNote", "TicketNote"), number = If(kind = "TA", "BillNo", "TicketNo"), status = If(kind = "TA", "TA_Status", "KOT_Status")
            Using cmd As New SqlCommand("SELECT TOP(1) ID," & number & "," & status & " FROM dbo." & table & " WHERE " & note & " LIKE @marker ORDER BY ID DESC", connection, transaction)
                cmd.Parameters.AddWithValue("@marker", "%" & Marker(id) & "%")
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        foundId = Convert.ToInt32(reader(0))
                        nativeNumber = Convert.ToString(reader(1)).Trim()
                        nativeStatus = Convert.ToString(reader(2)).Trim()
                        Return True
                    End If
                End Using
            End Using
            Return False
        End Function
        Public Shared Function Claim(connection As SqlConnection, id As Guid, token As Guid, user As String, resumeOrder As Boolean) As JObject
            ' A crashed save may have persisted its header before all lines, or a concurrent
            ' auto()/auto2() call may have shifted its ID. Check both LegacyId and [WEB:guid].
            Dim legacy As Integer = 0, kind As String = ""
            Using check As New SqlCommand("SELECT LegacyType,LegacyId,Payload FROM dbo.HitechOnlineOrders WHERE OrderId=@id AND State='Loading'", connection)
                check.Parameters.AddWithValue("@id", id)
                Using reader = check.ExecuteReader()
                    If reader.Read() Then
                        kind = Convert.ToString(reader(0)) : legacy = If(reader.IsDBNull(1), 0, CInt(reader(1)))
                        If kind = "" AndAlso Not reader.IsDBNull(2) Then
                            kind = If(CStr(JObject.Parse(CStr(reader(2)))("mode")) = "takeaway", "TA", "KOT")
                        End If
                    End If
                End Using
            End Using
            If kind <> "" Then
                If legacy > 0 Then
                    Dim table = If(kind = "TA", "RestaurantPOS_BillingInfoTA", "RestaurantPOS_OrderInfoKOT"), note = If(kind = "TA", "BillNote", "TicketNote")
                    Using check As New SqlCommand("SELECT " & note & " FROM dbo." & table & " WHERE ID=@id", connection)
                        check.Parameters.AddWithValue("@id", legacy)
                        If Convert.ToString(check.ExecuteScalar()).Contains(Marker(id)) Then Throw New InvalidOperationException("This order already has a saved or partial POS record. Review that record instead of loading it again.")
                    End Using
                End If
                Dim foundId As Integer = 0, foundNum As String = Nothing, foundStatus As String = Nothing
                If FindNativeRecordByMarker(connection, Nothing, kind, id, foundId, foundNum, foundStatus) Then
                    Throw New InvalidOperationException("This order already has a saved or partial POS record (" & foundNum & "). Review that record instead of loading it again.")
                End If
            End If
            Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET State='Loading',ClaimToken=@token,ClaimUser=@user,ClaimHeartbeatUtc=GETUTCDATE() WHERE OrderId=@id AND (State='New' OR (State='Loading' AND (ClaimToken=@token OR (@resume=1 AND ClaimHeartbeatUtc<DATEADD(second,-120,GETUTCDATE()))))); IF @@ROWCOUNT<>1 RAISERROR('This order is already open or has been processed. Close the other online cart before resuming.',16,1); ELSE SELECT Payload FROM dbo.HitechOnlineOrders WHERE OrderId=@id;", connection)
                command.Parameters.AddWithValue("@id", id) : command.Parameters.AddWithValue("@token", token) : command.Parameters.AddWithValue("@user", user) : command.Parameters.AddWithValue("@resume", resumeOrder)
                Return JObject.Parse(CStr(command.ExecuteScalar()))
            End Using
        End Function
        Public Shared Sub SetLoadedId(connection As SqlConnection, id As Guid, token As Guid, mode As String, legacyId As Integer)
            If legacyId < 1 OrElse (mode <> "TA" AndAlso mode <> "KOT") Then Throw New InvalidOperationException("The POS could not prepare a new order number.")
            Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET LegacyType=@type,LegacyId=@legacy WHERE OrderId=@id AND State='Loading' AND ClaimToken=@token; IF @@ROWCOUNT<>1 RAISERROR('Online order ownership changed.',16,1)", connection)
                command.Parameters.AddWithValue("@id", id) : command.Parameters.AddWithValue("@token", token) : command.Parameters.AddWithValue("@type", mode) : command.Parameters.AddWithValue("@legacy", legacyId) : command.ExecuteNonQuery()
            End Using
        End Sub
        Public Shared Sub AssertClaim(connection As SqlConnection, id As Guid, token As Guid, legacyId As Integer)
            Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET ClaimHeartbeatUtc=GETUTCDATE() WHERE OrderId=@id AND ClaimToken=@token AND State='Loading' AND LegacyId=@legacy; IF @@ROWCOUNT<>1 RAISERROR('This online order is no longer owned by this cart. Open Online orders to review it before saving.',16,1)", connection)
                command.Parameters.AddWithValue("@id", id) : command.Parameters.AddWithValue("@token", token) : command.Parameters.AddWithValue("@legacy", legacyId) : command.ExecuteNonQuery()
            End Using
        End Sub
        Public Shared Sub Heartbeat(connection As SqlConnection, token As Guid)
            Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET ClaimHeartbeatUtc=GETUTCDATE() WHERE ClaimToken=@token AND State='Loading'", connection)
                command.Parameters.AddWithValue("@token", token) : command.ExecuteNonQuery()
            End Using
        End Sub
        Public Shared Function Marker(id As Guid) As String
            Return "[WEB:" & id.ToString("N") & "]"
        End Function
        Public Shared Sub Reject(connection As SqlConnection, id As Guid, reason As String)
            If String.IsNullOrWhiteSpace(reason) OrElse reason.Length > 250 Then Throw New ArgumentException("Enter a reason (up to 250 characters).")
            Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET State='Rejected',DesiredStatus='Rejected',Reason=@reason WHERE OrderId=@id AND State='New'; IF @@ROWCOUNT<>1 RAISERROR('Only a new, unopened order can be rejected here.',16,1)", connection)
                command.Parameters.AddWithValue("@id", id) : command.Parameters.AddWithValue("@reason", reason.Trim()) : command.ExecuteNonQuery()
            End Using
        End Sub
        Public Shared Sub ReleaseClaim(connection As SqlConnection, id As Guid, token As Guid)
            Using transaction = connection.BeginTransaction(IsolationLevel.Serializable)
                Dim kind As String = "", legacy As Integer = 0
                Using command As New SqlCommand("SELECT LegacyType,LegacyId FROM dbo.HitechOnlineOrders WITH(UPDLOCK,HOLDLOCK) WHERE OrderId=@id AND ClaimToken=@token AND State='Loading'", connection, transaction)
                    command.Parameters.AddWithValue("@id", id) : command.Parameters.AddWithValue("@token", token)
                    Using reader = command.ExecuteReader()
                        If Not reader.Read() Then Throw New InvalidOperationException("This order is not held by this cart.")
                        kind = Convert.ToString(reader(0)) : legacy = If(reader.IsDBNull(1), 0, CInt(reader(1)))
                    End Using
                End Using
                If kind <> "" Then
                    If legacy > 0 Then
                        Dim table = If(kind = "TA", "RestaurantPOS_BillingInfoTA", "RestaurantPOS_OrderInfoKOT"), note = If(kind = "TA", "BillNote", "TicketNote")
                        Using command As New SqlCommand("SELECT " & note & " FROM dbo." & table & " WHERE ID=@id", connection, transaction)
                            command.Parameters.AddWithValue("@id", legacy)
                            If Convert.ToString(command.ExecuteScalar()).Contains(Marker(id)) Then Throw New InvalidOperationException("This order already has a saved or partial POS record. Review that record instead of creating another.")
                        End Using
                    End If
                    Dim foundId As Integer = 0, foundNum As String = Nothing, foundStatus As String = Nothing
                    If FindNativeRecordByMarker(connection, transaction, kind, id, foundId, foundNum, foundStatus) Then
                        Throw New InvalidOperationException("This order already has a saved or partial POS record (" & foundNum & "). Review that record instead of creating another.")
                    End If
                End If
                Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET State='New',ClaimToken=NULL,ClaimUser=NULL,ClaimHeartbeatUtc=NULL,LegacyType=NULL,LegacyId=NULL WHERE OrderId=@id", connection, transaction)
                    command.Parameters.AddWithValue("@id", id) : command.ExecuteNonQuery()
                End Using
                transaction.Commit()
            End Using
        End Sub
        Public Shared Function Reconcile(connection As SqlConnection) As List(Of Guid)
            Dim rows As New DataTable(), linked As New List(Of Guid)()
            Using command As New SqlCommand("SELECT TOP(150) OrderId,LegacyType,LegacyId,Payload,State FROM dbo.HitechOnlineOrders WHERE State IN('Loading','Bound') AND LegacyId IS NOT NULL AND DesiredStatus NOT IN('Completed','Cancelled') ORDER BY CASE WHEN State='Loading' THEN 0 ELSE 1 END,ReceivedUtc DESC", connection)
                Using reader = command.ExecuteReader()
                    rows.Load(reader)
                End Using
            End Using
            For Each row As DataRow In rows.Rows
                Dim id = DirectCast(row("OrderId"), Guid), mode = CStr(row("LegacyType")), legacy = CInt(row("LegacyId")), order = JObject.Parse(CStr(row("Payload")))
                Dim header = If(mode = "TA", "RestaurantPOS_BillingInfoTA", "RestaurantPOS_OrderInfoKOT")
                Dim note = If(mode = "TA", "BillNote", "TicketNote"), number = If(mode = "TA", "BillNo", "TicketNo"), status = If(mode = "TA", "TA_Status", "KOT_Status")
                Dim nativeNumber As String = Nothing, nativeStatus As String = Nothing
                Dim actualLegacy As Integer = legacy
                Using command As New SqlCommand("SELECT " & note & "," & number & "," & status & " FROM dbo." & header & " WHERE ID=@id", connection)
                    command.Parameters.AddWithValue("@id", legacy)
                    Using reader = command.ExecuteReader()
                        If reader.Read() AndAlso Convert.ToString(reader(0)).Contains(Marker(id)) Then
                            nativeNumber = Convert.ToString(reader(1)).Trim() : nativeStatus = Convert.ToString(reader(2)).Trim()
                        End If
                    End Using
                End Using
                ' Fallback for multi-terminal ID shift when frmPOS.auto()/auto2() bumped the ID at save time.
                If nativeStatus Is Nothing AndAlso CStr(row("State")) = "Loading" Then
                    Dim shiftedId As Integer = 0
                    If FindNativeRecordByMarker(connection, Nothing, mode, id, shiftedId, nativeNumber, nativeStatus) Then
                        actualLegacy = shiftedId
                    End If
                End If
                If nativeStatus Is Nothing Then
                    If CStr(row("State")) = "Bound" Then nativeStatus = "Void" Else Continue For
                End If
                If nativeStatus = "Void" AndAlso CStr(row("State")) = "Bound" Then
                    Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET DesiredStatus='Cancelled',Reason='The POS order was cancelled. Contact the restaurant about payment arrangements.' WHERE OrderId=@id", connection)
                        command.Parameters.AddWithValue("@id", id) : command.ExecuteNonQuery()
                    End Using
                    Continue For
                End If
                If CStr(row("State")) = "Loading" Then
                    Dim table = If(mode = "TA", "RestaurantPOS_OrderedProductBillTA", "RestaurantPOS_OrderedProductKOT"), key = If(mode = "TA", "BillID", "TicketID")
                    Dim count As Integer, qty As Decimal, total As Decimal
                    Using command As New SqlCommand("SELECT COUNT(*),ISNULL(SUM(Quantity),0),ISNULL(SUM(TotalAmount),0) FROM dbo." & table & " WHERE " & key & "=@id", connection)
                        command.Parameters.AddWithValue("@id", actualLegacy)
                        Using reader = command.ExecuteReader()
                            reader.Read() : count = CInt(reader(0)) : qty = CDec(reader(1)) : total = CDec(reader(2))
                        End Using
                    End Using
                    Dim lines = DirectCast(order("quote")("lines"), JArray)
                    Dim expectedTotal As Decimal = lines.Cast(Of JObject)().Sum(Function(line) CDec(line("totalCents")) / 100D)
                    If count <> lines.Count OrElse qty <> CDec(order("quote")("quantity")) OrElse total <> expectedTotal Then Continue For
                    Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET State='Bound',DesiredStatus='Accepted',LegacyId=@legacy,LegacyNumber=@number WHERE OrderId=@id AND State='Loading'", connection)
                        command.Parameters.AddWithValue("@legacy", actualLegacy) : command.Parameters.AddWithValue("@number", nativeNumber) : command.Parameters.AddWithValue("@id", id) : command.ExecuteNonQuery()
                    End Using
                    linked.Add(id)
                End If
                ' Payment alone is not fulfilment: kitchen progress is changed by staff.
            Next
            Return linked
        End Function
        Public Shared Function PendingStatuses(connection As SqlConnection, origin As String) As DataTable
            Dim result As New DataTable()
            Using command As New SqlCommand("SELECT TOP(100) OrderId,DesiredStatus,RemoteStatus,Reason FROM dbo.HitechOnlineOrders WHERE Origin=@origin AND DesiredStatus<>RemoteStatus ORDER BY ReceivedUtc", connection)
                command.Parameters.AddWithValue("@origin", origin)
                Using reader = command.ExecuteReader()
                    result.Load(reader)
                End Using
            End Using
            Return result
        End Function
        Public Shared Sub MarkSynced(connection As SqlConnection, id As Guid, status As String)
            Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET RemoteStatus=@status WHERE OrderId=@id", connection)
                command.Parameters.AddWithValue("@status", status) : command.Parameters.AddWithValue("@id", id) : command.ExecuteNonQuery()
            End Using
        End Sub
        Public Shared Sub Progress(connection As SqlConnection, id As Guid, status As String)
            If status <> "Preparing" AndAlso status <> "Ready" AndAlso status <> "Completed" Then Throw New ArgumentException("Invalid online order progress.")
            Using command As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET DesiredStatus=@status WHERE OrderId=@id AND State='Bound' AND (DesiredStatus=@status OR (DesiredStatus='Accepted' AND @status IN('Preparing','Ready','Completed')) OR (DesiredStatus='Preparing' AND @status IN('Ready','Completed')) OR (DesiredStatus='Ready' AND @status='Completed')); IF @@ROWCOUNT<>1 RAISERROR('Save the order first; progress cannot move backwards after it is saved.',16,1)", connection)
                command.Parameters.AddWithValue("@status", status) : command.Parameters.AddWithValue("@id", id) : command.ExecuteNonQuery()
            End Using
        End Sub
    End Class
End Namespace
