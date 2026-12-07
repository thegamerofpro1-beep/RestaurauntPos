Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Data
Imports System.Data.SqlClient
Imports System.Drawing
Imports System.Globalization
Imports System.Linq
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class AutoDispatchedOrder
        Public ReadOnly OrderId As Guid
        Public ReadOnly Reference As String
        Public ReadOnly Mode As String
        Public ReadOnly TableNo As String
        Public ReadOnly LegacyType As String
        Public ReadOnly LegacyId As Integer
        Public ReadOnly LegacyNumber As String
        Public ReadOnly Printed As Boolean
        Public ReadOnly PrintError As String
        Public Sub New(orderId As Guid, reference As String, mode As String, tableNo As String, legacyType As String, legacyId As Integer, legacyNumber As String, printed As Boolean, printError As String)
            Me.OrderId = orderId : Me.Reference = reference : Me.Mode = mode : Me.TableNo = tableNo
            Me.LegacyType = legacyType : Me.LegacyId = legacyId : Me.LegacyNumber = legacyNumber
            Me.Printed = printed : Me.PrintError = printError
        End Sub
    End Class

    ''' <summary>
    ''' When enabled in Advanced Settings > Online ordering, immediately commits validated
    ''' incoming online orders into native POS KOT / Takeaway tables, marks dine-in tables
    ''' occupied (Red), prints kitchen KOT slips, and raises an event so open POS windows
    ''' display the table immediately.
    ''' </summary>
    Public NotInheritable Class OnlineAutoDispatcher
        Public Shared Event OrderAutoDispatched(info As AutoDispatchedOrder)

        Private Sub New()
        End Sub

        Public Shared Function ProcessNewOrders(connection As SqlConnection) As List(Of AutoDispatchedOrder)
            Dim dispatched As New List(Of AutoDispatchedOrder)()
            If Not ProductEdition.SupportsOnlineOrdering Then Return dispatched
            Dim hosting = SettingsHost.Current.OnlineOrders.Hosting
            If hosting Is Nothing OrElse Not hosting.AutoSendAndPrintKot Then Return dispatched

            Dim pending As New List(Of Tuple(Of Guid, String, JObject))()
            Using cmd As New SqlCommand("SELECT TOP(25) OrderId,Reference,Payload FROM dbo.HitechOnlineOrders WHERE State='New' ORDER BY ReceivedUtc", connection)
                cmd.CommandTimeout = 30
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        pending.Add(Tuple.Create(reader.GetGuid(0), Convert.ToString(reader(1)), JObject.Parse(Convert.ToString(reader(2)))))
                    End While
                End Using
            End Using
            If pending.Count = 0 Then Return dispatched

            Dim menu = OnlineMenu.Read(connection)
            For Each entry In pending
                Dim id = entry.Item1, reference = entry.Item2, order = entry.Item3
                Try
                    OnlineMenu.ValidateOrder(menu, order)
                    Dim result = CommitOrder(connection, id, reference, order)
                    If result IsNot Nothing Then
                        dispatched.Add(result)
                        Try
                            RaiseEvent OrderAutoDispatched(result)
                        Catch ex As Exception
                            Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online auto-dispatch UI notify", ex)
                        End Try
                    End If
                Catch ex As Exception
                    ' Leave unvalidated/conflicting orders in New for manual review in Online orders inbox.
                    Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online auto-dispatch " & reference, ex)
                End Try
            Next
            Return dispatched
        End Function

        Private Shared Function CommitOrder(connection As SqlConnection, id As Guid, reference As String, order As JObject) As AutoDispatchedOrder
            Dim mode = CStr(order("mode"))
            Dim isTakeaway = mode = "takeaway"
            Dim legacyType = If(isTakeaway, "TA", "KOT")
            Dim tableNo = If(isTakeaway, "", CStr(order("table")))
            Dim waiterId = CStr(order("waiter")?("id"))
            Dim operatorName = If(String.IsNullOrWhiteSpace(waiterId), "Online", waiterId)
            Dim quote = DirectCast(order("quote"), JObject)
            Dim lines = DirectCast(quote("lines"), JArray)
            Dim taxType = CStr(quote("taxType"))
            Dim noteText = OnlineStore.Marker(id) & " " & reference & " | " & CStr(order("customer")("name")) & " " & CStr(order("customer")("phone"))
            Dim orderNote = CStr(order("notes"))
            If Not String.IsNullOrWhiteSpace(orderNote) Then noteText &= Environment.NewLine & orderNote

            Dim legacyId As Integer = 0
            Dim legacyNumber As String = ""

            Using transaction = connection.BeginTransaction(IsolationLevel.Serializable)
                ' Ensure order is still New and has not already been claimed/saved.
                Using lockCmd As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET State='Loading',ClaimToken=@token,ClaimUser=@user,ClaimHeartbeatUtc=GETUTCDATE() WHERE OrderId=@id AND State='New'", connection, transaction)
                    lockCmd.Parameters.AddWithValue("@token", Guid.NewGuid())
                    lockCmd.Parameters.AddWithValue("@user", operatorName)
                    lockCmd.Parameters.AddWithValue("@id", id)
                    If lockCmd.ExecuteNonQuery() <> 1 Then
                        transaction.Rollback()
                        Return Nothing
                    End If
                End Using

                Dim headerTable = If(isTakeaway, "RestaurantPOS_BillingInfoTA", "RestaurantPOS_OrderInfoKOT")
                Dim noteCol = If(isTakeaway, "BillNote", "TicketNote")
                Using dupCheck As New SqlCommand("SELECT TOP(1) ID FROM dbo." & headerTable & " WITH(UPDLOCK,HOLDLOCK) WHERE " & noteCol & " LIKE @marker", connection, transaction)
                    dupCheck.Parameters.AddWithValue("@marker", "%" & OnlineStore.Marker(id) & "%")
                    Dim existing = dupCheck.ExecuteScalar()
                    If existing IsNot Nothing AndAlso Not Convert.IsDBNull(existing) Then
                        transaction.Rollback()
                        Return Nothing
                    End If
                End Using

                ' Next native ID & padded number matching frmPOS.GenerateID / GenerateID2
                Using idCmd As New SqlCommand("SELECT ISNULL(MAX(ID),0) FROM dbo." & headerTable & " WITH(UPDLOCK,HOLDLOCK)", connection, transaction)
                    legacyId = Convert.ToInt32(idCmd.ExecuteScalar()) + 1
                End Using
                Dim padded = If(legacyId <= 9999, legacyId.ToString("0000", CultureInfo.InvariantCulture), legacyId.ToString(CultureInfo.InvariantCulture))
                legacyNumber = If(isTakeaway, "TA-" & padded, "KOT-" & padded)

                Dim odn As String = "1"
                Using odnCmd As New SqlCommand("SELECT ISNULL(MAX(ODNo),0) FROM dbo.tblOrder WITH(UPDLOCK,HOLDLOCK)", connection, transaction)
                    odn = (Convert.ToInt32(odnCmd.ExecuteScalar()) + 1).ToString(CultureInfo.InvariantCulture)
                End Using
                Using odnInsert As New SqlCommand("INSERT INTO dbo.tblOrder(ODNo,BillNo) VALUES(@odn,@bill)", connection, transaction)
                    odnInsert.Parameters.AddWithValue("@odn", odn)
                    odnInsert.Parameters.AddWithValue("@bill", If(isTakeaway, legacyNumber, tableNo))
                    odnInsert.ExecuteNonQuery()
                End Using

                Dim linesTotal As Decimal = lines.Cast(Of JObject)().Sum(Function(line) CDec(line("totalCents")) / 100D)
                Dim grandTotal As Decimal = CDec(quote("grandTotalCents")) / 100D

                If isTakeaway Then
                    Dim parcel As Decimal = CDec(quote("chargeCents")) / 100D
                    Using hdr As New SqlCommand("INSERT INTO dbo.RestaurantPOS_BillingInfoTA(Id,BillNo,BillDate,GrandTotal,Cash,Change,Operator,SubTotal,ParcelCharges,PaymentMode,BillNote,ExchangeRate,CurrencyCode,TADiscountPer,TADiscountAmt,Member_ID,PhoneNo,ODN,TA_Status,GiftCardID,GiftCardAmount,LP,LA,CustomerName,TaxType,Tip,Card) VALUES(@id,@billNo,@dt,@grand,0,0,@op,@sub,@parcel,N'Cash',@note,1,N'MYR',0,0,N'',@phone,@odn,N'Unpaid',N'',0,0,0,@cust,@tax,0,0)", connection, transaction)
                        hdr.Parameters.AddWithValue("@id", legacyId)
                        hdr.Parameters.AddWithValue("@billNo", legacyNumber)
                        hdr.Parameters.AddWithValue("@dt", DateTime.Now)
                        hdr.Parameters.AddWithValue("@grand", grandTotal)
                        hdr.Parameters.AddWithValue("@op", operatorName)
                        hdr.Parameters.AddWithValue("@sub", linesTotal)
                        hdr.Parameters.AddWithValue("@parcel", parcel)
                        hdr.Parameters.AddWithValue("@note", noteText)
                        hdr.Parameters.AddWithValue("@phone", CStr(order("customer")("phone")))
                        hdr.Parameters.AddWithValue("@odn", odn)
                        hdr.Parameters.AddWithValue("@cust", CStr(order("customer")("name")))
                        hdr.Parameters.AddWithValue("@tax", taxType)
                        hdr.ExecuteNonQuery()
                    End Using

                    For Each line As JObject In lines
                        Using itemCmd As New SqlCommand("INSERT INTO dbo.RestaurantPOS_OrderedProductBillTA(BillID,Dish,Rate,Quantity,Amount,DiscountPer,DiscountAmount,STPer,STAmount,VATPer,VATAmount,SCPer,SCAmount,TotalAmount,Notes,Category,DishNameArabic) VALUES(@bid,@dish,@rate,@qty,@amt,0,0,@stPer,@stAmt,@vatPer,@vatAmt,0,0,@total,@notes,@cat,N'')", connection, transaction)
                            itemCmd.Parameters.AddWithValue("@bid", legacyId)
                            itemCmd.Parameters.AddWithValue("@dish", OnlineMenu.FormatNativeDishName(line))
                            itemCmd.Parameters.AddWithValue("@rate", CDec(line("rateCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@qty", CDec(line("quantity")))
                            itemCmd.Parameters.AddWithValue("@amt", CDec(line("amountCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@stPer", CDec(line("sstBps")) / 100D)
                            itemCmd.Parameters.AddWithValue("@stAmt", CDec(line("sstCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@vatPer", CDec(line("serviceBps")) / 100D)
                            itemCmd.Parameters.AddWithValue("@vatAmt", CDec(line("serviceCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@total", CDec(line("totalCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@notes", If(CStr(line("note")), ""))
                            itemCmd.Parameters.AddWithValue("@cat", CStr(line("category")))
                            itemCmd.ExecuteNonQuery()
                        End Using
                        DeductDishStock(connection, transaction, CStr(line("name")), CDec(line("quantity")))
                    Next
                Else
                    Using hdr As New SqlCommand("INSERT INTO dbo.RestaurantPOS_OrderInfoKOT(ID,TicketNo,BillDate,GrandTotal,TableNo,Operator,GroupName,TicketNote,KOT_Status,TaxType,NoOfPerson,ODNX) VALUES(@id,@ticketNo,@dt,@grand,@tableNo,@op,N'',@note,N'Open',@tax,1,@odn)", connection, transaction)
                        hdr.Parameters.AddWithValue("@id", legacyId)
                        hdr.Parameters.AddWithValue("@ticketNo", legacyNumber)
                        hdr.Parameters.AddWithValue("@dt", DateTime.Now)
                        hdr.Parameters.AddWithValue("@grand", linesTotal)
                        hdr.Parameters.AddWithValue("@tableNo", tableNo)
                        hdr.Parameters.AddWithValue("@op", operatorName)
                        hdr.Parameters.AddWithValue("@note", noteText)
                        hdr.Parameters.AddWithValue("@tax", taxType)
                        hdr.Parameters.AddWithValue("@odn", odn)
                        hdr.ExecuteNonQuery()
                    End Using

                    For Each line As JObject In lines
                        Using itemCmd As New SqlCommand("INSERT INTO dbo.RestaurantPOS_OrderedProductKOT(TicketID,Dish,Rate,Quantity,Amount,DiscountPer,DiscountAmount,STPer,STAmount,VATPer,VATAmount,SCPer,SCAmount,TotalAmount,Notes,Category,T_Number,DishNameArabic,ItemStatus) VALUES(@tid,@dish,@rate,@qty,@amt,0,0,@stPer,@stAmt,@vatPer,@vatAmt,0,0,@total,@notes,@cat,@tableNo,N'',N'New')", connection, transaction)
                            itemCmd.Parameters.AddWithValue("@tid", legacyId)
                            itemCmd.Parameters.AddWithValue("@dish", OnlineMenu.FormatNativeDishName(line))
                            itemCmd.Parameters.AddWithValue("@rate", CDec(line("rateCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@qty", CDec(line("quantity")))
                            itemCmd.Parameters.AddWithValue("@amt", CDec(line("amountCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@stPer", CDec(line("sstBps")) / 100D)
                            itemCmd.Parameters.AddWithValue("@stAmt", CDec(line("sstCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@vatPer", CDec(line("serviceBps")) / 100D)
                            itemCmd.Parameters.AddWithValue("@vatAmt", CDec(line("serviceCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@total", CDec(line("totalCents")) / 100D)
                            itemCmd.Parameters.AddWithValue("@notes", If(CStr(line("note")), ""))
                            itemCmd.Parameters.AddWithValue("@cat", CStr(line("category")))
                            itemCmd.Parameters.AddWithValue("@tableNo", tableNo)
                            itemCmd.ExecuteNonQuery()
                        End Using
                        DeductDishStock(connection, transaction, CStr(line("name")), CDec(line("quantity")))
                    Next

                    ' Mark table occupied (Red) so POS table views & waiter portal display it immediately.
                    Using tblCmd As New SqlCommand("UPDATE dbo.R_Table SET BkColor=@red WHERE TableNo=@tableNo", connection, transaction)
                        tblCmd.Parameters.AddWithValue("@red", Color.Red.ToArgb())
                        tblCmd.Parameters.AddWithValue("@tableNo", tableNo)
                        tblCmd.ExecuteNonQuery()
                    End Using
                End If

                Using bindCmd As New SqlCommand("UPDATE dbo.HitechOnlineOrders SET State='Bound',DesiredStatus='Accepted',LegacyType=@type,LegacyId=@legacy,LegacyNumber=@num WHERE OrderId=@id", connection, transaction)
                    bindCmd.Parameters.AddWithValue("@type", legacyType)
                    bindCmd.Parameters.AddWithValue("@legacy", legacyId)
                    bindCmd.Parameters.AddWithValue("@num", legacyNumber)
                    bindCmd.Parameters.AddWithValue("@id", id)
                    bindCmd.ExecuteNonQuery()
                End Using

                transaction.Commit()
            End Using

            ' Print KOT slip(s) per configured Kitchen printer outside the DB transaction.
            Dim printError As String = ""
            Dim printed As Boolean = False
            Try
                printed = PrintKotSlips(connection, isTakeaway, legacyId)
            Catch ex As Exception
                printError = ex.Message
                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online auto-print KOT " & legacyNumber, ex)
            End Try

            Return New AutoDispatchedOrder(id, reference, mode, tableNo, legacyType, legacyId, legacyNumber, printed, printError)
        End Function

        Private Shared Sub DeductDishStock(connection As SqlConnection, transaction As SqlTransaction, dishName As String, qty As Decimal)
            Using cmd As New SqlCommand("UPDATE dbo.Temp_Stock_Store SET Qty = Qty - @qty WHERE Dish = @dish", connection, transaction)
                cmd.Parameters.AddWithValue("@qty", qty)
                cmd.Parameters.AddWithValue("@dish", dishName)
                cmd.ExecuteNonQuery()
            End Using
        End Sub

        Private Shared Function PrintKotSlips(connection As SqlConnection, isTakeaway As Boolean, legacyId As Integer) As Boolean
            Dim kitchens As New List(Of String)()
            Dim kitchenSql = If(isTakeaway,
                "SELECT DISTINCT RTRIM(Kitchen.Kitchenname) FROM Category INNER JOIN Kitchen ON Category.Kitchen = Kitchen.Kitchenname INNER JOIN RestaurantPOS_OrderedProductBillTA ON Category.CategoryName = RestaurantPOS_OrderedProductBillTA.Category WHERE RestaurantPOS_OrderedProductBillTA.BillID=@id",
                "SELECT DISTINCT RTRIM(Kitchen.Kitchenname) FROM Category INNER JOIN Kitchen ON Category.Kitchen = Kitchen.Kitchenname INNER JOIN RestaurantPOS_OrderedProductKOT ON Category.CategoryName = RestaurantPOS_OrderedProductKOT.Category WHERE RestaurantPOS_OrderedProductKOT.TicketID=@id")
            Using cmd As New SqlCommand(kitchenSql, connection)
                cmd.Parameters.AddWithValue("@id", legacyId)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        Dim k = Convert.ToString(reader(0)).Trim()
                        If k <> "" Then kitchens.Add(k)
                    End While
                End Using
            End Using
            If kitchens.Count = 0 Then Return False

            Dim anyPrinted As Boolean = False
            For Each kitchen In kitchens
                Dim printers = GetEnabledKitchenPrinters(connection, kitchen)
                If printers.Count = 0 Then Continue For
                If isTakeaway Then
                    PrintTakeawayKot(connection, legacyId, kitchen, printers)
                Else
                    PrintDineInKot(connection, legacyId, kitchen, printers)
                End If
                anyPrinted = True
            Next
            Return anyPrinted
        End Function

        Private Shared Sub PrintDineInKot(connection As SqlConnection, ticketId As Integer, kitchen As String, printers As List(Of String))
            Dim ds As New DataSet()
            Dim sql = "SELECT DISTINCT ODNX,DishNameArabic,ItemStatus,TicketNote,SCper,SCAmount,RestaurantPOS_OrderedProductKOT.OP_ID,RestaurantPOS_OrderedProductKOT.Notes,Operator,GroupName,RestaurantPOS_OrderedProductKOT.TicketID,RestaurantPOS_OrderedProductKOT.Dish,RestaurantPOS_OrderedProductKOT.VATPer,RestaurantPOS_OrderedProductKOT.VATAmount,RestaurantPOS_OrderedProductKOT.STPer,RestaurantPOS_OrderedProductKOT.STAmount,RestaurantPOS_OrderedProductKOT.DiscountPer,RestaurantPOS_OrderedProductKOT.DiscountAmount,RestaurantPOS_OrderedProductKOT.Rate,RestaurantPOS_OrderedProductKOT.Quantity,RestaurantPOS_OrderedProductKOT.Amount,RestaurantPOS_OrderedProductKOT.TotalAmount,RestaurantPOS_OrderInfoKOT.ID,RestaurantPOS_OrderInfoKOT.TicketNo,RestaurantPOS_OrderInfoKOT.TableNo,RestaurantPOS_OrderInfoKOT.BillDate,RestaurantPOS_OrderInfoKOT.GrandTotal FROM Category INNER JOIN Kitchen ON Category.Kitchen = Kitchen.Kitchenname INNER JOIN RestaurantPOS_OrderedProductKOT ON Category.CategoryName = RestaurantPOS_OrderedProductKOT.Category INNER JOIN RestaurantPOS_OrderInfoKOT ON RestaurantPOS_OrderedProductKOT.TicketID = RestaurantPOS_OrderInfoKOT.ID WHERE TicketID=@id AND KitchenName=@kitchen ORDER BY 4"
            Using cmd As New SqlCommand(sql, connection), adp As New SqlDataAdapter(cmd)
                cmd.Parameters.AddWithValue("@id", ticketId)
                cmd.Parameters.AddWithValue("@kitchen", kitchen)
                adp.Fill(ds, "RestaurantPOS_OrderInfoKOT")
                adp.Fill(ds, "Category")
                adp.Fill(ds, "Kitchen")
                adp.Fill(ds, "RestaurantPOS_OrderedProductKOT")
            End Using
            Using hCmd As New SqlCommand("SELECT * FROM Hotel", connection), hAdp As New SqlDataAdapter(hCmd)
                hAdp.Fill(ds, "Hotel")
            End Using
            Using rpt As New rptRestaurantPOSKOTInvoice_Kitchen()
                rpt.SetDataSource(ds)
                rpt.SetParameterValue("p1", kitchen)
                For Each pr In printers
                    rpt.PrintOptions.PrinterName = pr
                    rpt.PrintOptions.DissociatePageSizeAndPrinterPaperSize = True
                    rpt.PrintOptions.PaperSize = CrystalDecisions.[Shared].PaperSize.DefaultPaperSize
                    rpt.PrintToPrinter(1, False, 0, 0)
                Next
                rpt.Close()
            End Using
        End Sub

        Private Shared Sub PrintTakeawayKot(connection As SqlConnection, billId As Integer, kitchen As String, printers As List(Of String))
            Dim ds As New DataSet()
            Dim sql = "SELECT DISTINCT DishNameArabic,CustomerName,PhoneNo,ODN,BillNote,SCPer,SCAmount,RestaurantPOS_OrderedProductBillTA.OP_ID,RestaurantPOS_OrderedProductBillTA.Notes,Operator,PaymentMode,CurrencyCode,ParcelCharges,SubTotal,RestaurantPOS_OrderedProductBillTA.BillID,RestaurantPOS_OrderedProductBillTA.Dish,RestaurantPOS_OrderedProductBillTA.VATPer,RestaurantPOS_OrderedProductBillTA.VATAmount,RestaurantPOS_OrderedProductBillTA.STPer,RestaurantPOS_OrderedProductBillTA.STAmount,RestaurantPOS_OrderedProductBillTA.DiscountPer,RestaurantPOS_OrderedProductBillTA.DiscountAmount,RestaurantPOS_OrderedProductBillTA.Rate,RestaurantPOS_OrderedProductBillTA.Quantity,RestaurantPOS_OrderedProductBillTA.Amount,RestaurantPOS_OrderedProductBillTA.TotalAmount,RestaurantPOS_BillingInfoTA.ID,RestaurantPOS_BillingInfoTA.BillNo,RestaurantPOS_BillingInfoTA.BillDate,RestaurantPOS_BillingInfoTA.GrandTotal,Cash,Change FROM Category INNER JOIN Kitchen ON Category.Kitchen = Kitchen.Kitchenname INNER JOIN RestaurantPOS_OrderedProductBillTA ON Category.CategoryName = RestaurantPOS_OrderedProductBillTA.Category INNER JOIN RestaurantPOS_BillingInfoTA ON RestaurantPOS_OrderedProductBillTA.BillID = RestaurantPOS_BillingInfoTA.ID WHERE BillID=@id AND KitchenName=@kitchen ORDER BY 7"
            Using cmd As New SqlCommand(sql, connection), adp As New SqlDataAdapter(cmd)
                cmd.Parameters.AddWithValue("@id", billId)
                cmd.Parameters.AddWithValue("@kitchen", kitchen)
                adp.Fill(ds, "RestaurantPOS_BillingInfoTA")
                adp.Fill(ds, "Category")
                adp.Fill(ds, "Kitchen")
                adp.Fill(ds, "RestaurantPOS_OrderedProductBillTA")
            End Using
            Using hCmd As New SqlCommand("SELECT * FROM Hotel", connection), hAdp As New SqlDataAdapter(hCmd)
                hAdp.Fill(ds, "Hotel")
            End Using
            Using rpt As New rptRestaurantPOSTAInvoice_Kitchen()
                rpt.SetDataSource(ds)
                rpt.SetParameterValue("p1", kitchen)
                For Each pr In printers
                    rpt.PrintOptions.PrinterName = pr
                    rpt.PrintOptions.DissociatePageSizeAndPrinterPaperSize = True
                    rpt.PrintOptions.PaperSize = CrystalDecisions.[Shared].PaperSize.DefaultPaperSize
                    rpt.PrintToPrinter(1, False, 0, 0)
                Next
                rpt.Close()
            End Using
        End Sub

        Private Shared Function GetEnabledKitchenPrinters(connection As SqlConnection, kitchen As String) As List(Of String)
            Dim printers As New List(Of String)()
            Using cmd As New SqlCommand("SELECT RTRIM(Printer) FROM Kitchen WHERE KitchenName=@k AND IsEnabled='Yes'", connection)
                cmd.Parameters.AddWithValue("@k", kitchen)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() AndAlso Not reader.IsDBNull(0) Then
                        Dim p = reader.GetString(0).Trim()
                        If p <> "" Then printers.Add(p)
                    End If
                End Using
            End Using
            Dim hasP2 As Boolean = False, hasP3 As Boolean = False
            Using schemaCmd As New SqlCommand("SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME='Kitchen' AND COLUMN_NAME IN ('Printer2','Printer3')", connection)
                Using reader = schemaCmd.ExecuteReader()
                    While reader.Read()
                        Dim col = reader.GetString(0).Trim()
                        If col.Equals("Printer2", StringComparison.OrdinalIgnoreCase) Then hasP2 = True
                        If col.Equals("Printer3", StringComparison.OrdinalIgnoreCase) Then hasP3 = True
                    End While
                End Using
            End Using
            If hasP2 OrElse hasP3 Then
                Dim selectCols = If(hasP2, "RTRIM(ISNULL(Printer2,''))", "''") & "," & If(hasP3, "RTRIM(ISNULL(Printer3,''))", "''")
                Using extraCmd As New SqlCommand("SELECT " & selectCols & " FROM Kitchen WHERE KitchenName=@k AND IsEnabled='Yes'", connection)
                    extraCmd.Parameters.AddWithValue("@k", kitchen)
                    Using reader = extraCmd.ExecuteReader()
                        If reader.Read() Then
                            For idx = 0 To 1
                                Dim p = Convert.ToString(reader(idx)).Trim()
                                If p <> "" AndAlso Not printers.Any(Function(x) x.Equals(p, StringComparison.OrdinalIgnoreCase)) Then printers.Add(p)
                            Next
                        End If
                    End Using
                End Using
            End If
            Return printers
        End Function
    End Class
End Namespace
