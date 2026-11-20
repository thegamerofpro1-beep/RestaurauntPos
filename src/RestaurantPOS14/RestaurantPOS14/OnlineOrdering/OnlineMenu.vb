Option Strict On
Imports System
Imports System.Data.SqlClient
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OnlineMenu
        Public Shared Function Read(connection As SqlConnection) As JObject
            Dim result As New JObject From {{"name", "Restaurant"}, {"address", ""}, {"taxType", "Exclusive"}, {"parcelCents", 0}, {"deliveryCents", 0}}
            Using command As New SqlCommand("SELECT TOP(1) HotelName,AddressLine1,AddressLine2,AddressLine3,CurrencyCode FROM Hotel ORDER BY Id", connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    If reader.Read() Then
                        Dim currency = Convert.ToString(reader(4)).Trim()
                        If currency <> "" AndAlso Not currency.Equals("MYR", StringComparison.OrdinalIgnoreCase) Then Throw New InvalidOperationException("Online ordering currently requires the restaurant currency to be MYR.")
                        result("name") = If(reader.IsDBNull(0), "Restaurant", Convert.ToString(reader(0)).Trim())
                        result("address") = String.Join(", ", New String() {Convert.ToString(reader(1)).Trim(), Convert.ToString(reader(2)).Trim(), Convert.ToString(reader(3)).Trim()}).Trim(" "c, ","c)
                    End If
                End Using
            End Using
            Dim takeaway As Boolean = True
            Using command As New SqlCommand("SELECT TOP(1) TaxType,ParcelCharges,TA FROM OtherSetting ORDER BY ID", connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    If reader.Read() Then
                        result("taxType") = If(Convert.ToString(reader(0)).Trim().Equals("Inclusive", StringComparison.OrdinalIgnoreCase), "Inclusive", "Exclusive")
                        result("parcelCents") = Cents(If(reader.IsDBNull(1), 0D, Convert.ToDecimal(reader(1))))
                        takeaway = Convert.ToString(reader(2)).Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase)
                    End If
                End Using
            End Using
            Dim tables As New JArray()
            Using command As New SqlCommand("SELECT RTRIM(TableNo) FROM R_Table WHERE Status='Activate' ORDER BY TableNo", connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    While reader.Read()
                        tables.Add(Convert.ToString(reader(0)))
                    End While
                End Using
            End Using
            result("tables") = tables
            Dim modes As New JArray()
            If tables.Count > 0 Then modes.Add("dinein")
            If takeaway Then modes.Add("takeaway")
            If modes.Count = 0 Then Throw New InvalidOperationException("Enable take-away or an active dine-in table before publishing the online menu.")
            result("modes") = modes
            Dim items As New JArray()
            Using command As New SqlCommand("SELECT d.DishName,RTRIM(d.Category),d.DIRate,d.TARate,ISNULL(c.ST,0),ISNULL(c.VAT,0) FROM Dish d INNER JOIN Category c ON c.CategoryName=d.Category WHERE d.MI_Status='Active' ORDER BY d.DishName", connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    While reader.Read()
                        Dim name = Convert.ToString(reader(0))
                        Dim prices As New JObject()
                        If Not reader.IsDBNull(2) Then prices("dinein") = Cents(Convert.ToDecimal(reader(2)))
                        If Not reader.IsDBNull(3) Then prices("takeaway") = Cents(Convert.ToDecimal(reader(3)))
                        Dim sst = Cents(Convert.ToDecimal(reader(4))), service = Cents(Convert.ToDecimal(reader(5)))
                        If sst > 10000 OrElse service > 10000 Then Throw New InvalidOperationException("A category tax percentage is outside 0–100%.")
                        items.Add(New JObject From {{"id", StableId(name)}, {"name", name}, {"category", Convert.ToString(reader(1))}, {"prices", prices}, {"sstBps", sst}, {"serviceBps", service}, {"available", True}})
                    End While
                End Using
            End Using
            result("items") = items
            result("version") = StableId(result.ToString(Formatting.None))
            Return result
        End Function

        Public Shared Function StableId(value As String) As String
            Using digest = SHA256.Create()
                Return BitConverter.ToString(digest.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").ToLowerInvariant()
            End Using
        End Function

        Public Shared Function Cents(value As Decimal) As Long
            If value < 0D OrElse value > 1000000D Then Throw New InvalidOperationException("A menu price or charge is outside the supported range.")
            Return Decimal.ToInt64(Decimal.Round(value * 100D, 0, MidpointRounding.ToEven))
        End Function

        Public Shared Sub ValidateOrder(menu As JObject, order As JObject)
            Dim quote = DirectCast(order("quote"), JObject), mode = CStr(order("mode"))
            If mode <> "dinein" AndAlso mode <> "takeaway" Then Throw New InvalidOperationException("This POS supports online dine-in and take-away orders.")
            If Not DirectCast(menu("modes"), JArray).Any(Function(value) CStr(value) = mode) Then Throw New InvalidOperationException("This ordering option is no longer enabled.")
            If CStr(quote("taxType")) <> CStr(menu("taxType")) Then Throw New InvalidOperationException("Tax settings changed. Contact the customer before accepting this order.")
            Dim lines = DirectCast(quote("lines"), JArray)
            If lines.Count < 1 OrElse lines.Count > 50 Then Throw New InvalidOperationException("Invalid online order item count.")
            Dim index As New Dictionary(Of String, JObject)(StringComparer.Ordinal)
            For Each item As JObject In DirectCast(menu("items"), JArray)
                index.Add(CStr(item("id")), item)
            Next
            Dim totals As Long = 0, quantity As Integer = 0, subtotal As Long = 0, taxTotal As Long = 0, serviceTotal As Long = 0
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each line As JObject In lines
                If Not seen.Add(CStr(line("id"))) Then Throw New InvalidOperationException("Duplicate online order item.")
                Dim item As JObject = Nothing
                If Not index.TryGetValue(CStr(line("id")), item) Then Throw New InvalidOperationException("A dish is no longer available. Contact the customer before accepting.")
                Dim qty = CInt(line("quantity"))
                If qty < 1 OrElse qty > 99 Then Throw New InvalidOperationException("Invalid online quantity.")
                quantity += qty
                Dim rate = CLng(item("prices")(mode)), sst = CLng(item("sstBps")), service = CLng(item("serviceBps"))
                Dim amount = rate * qty, inclusive = CStr(menu("taxType")) = "Inclusive"
                Dim sstAmount = CLng(Decimal.Round(CDec(amount) * sst / If(inclusive, 10000L + sst, 10000L), 0, MidpointRounding.ToEven))
                Dim serviceAmount = CLng(Decimal.Round(CDec(amount) * service / If(inclusive, 10000L + service, 10000L), 0, MidpointRounding.ToEven))
                Dim total = amount + If(inclusive, 0L, sstAmount + serviceAmount)
                If CLng(line("rateCents")) <> rate OrElse CLng(line("sstBps")) <> sst OrElse CLng(line("serviceBps")) <> service OrElse CLng(line("amountCents")) <> amount OrElse CLng(line("sstCents")) <> sstAmount OrElse CLng(line("serviceCents")) <> serviceAmount OrElse CLng(line("totalCents")) <> total OrElse CStr(line("name")) <> CStr(item("name")) Then Throw New InvalidOperationException("Prices or taxes differ from the current POS menu. Contact the customer before accepting.")
                totals += total
                subtotal += amount : taxTotal += sstAmount : serviceTotal += serviceAmount
            Next
            If quantity > 500 OrElse quantity <> CInt(quote("quantity")) Then Throw New InvalidOperationException("Invalid order quantity.")
            Dim charge = If(mode = "takeaway", CLng(menu("parcelCents")), 0L)
            Dim payable = CLng(Decimal.Round(CDec(totals + charge) / 10D, 0, MidpointRounding.AwayFromZero) * 10D)
            If CLng(quote("chargeCents")) <> charge OrElse CLng(quote("grandTotalCents")) <> payable Then Throw New InvalidOperationException("The online total differs from the POS. Contact the customer before accepting.")
            If CLng(quote("subtotalCents")) <> subtotal OrElse CLng(quote("sstCents")) <> taxTotal OrElse CLng(quote("serviceCents")) <> serviceTotal OrElse CLng(quote("roundingCents")) <> payable - totals - charge Then Throw New InvalidOperationException("The online order totals are inconsistent.")
            If mode = "dinein" AndAlso Not DirectCast(menu("tables"), JArray).Any(Function(value) CStr(value) = CStr(order("table"))) Then Throw New InvalidOperationException("This table is no longer available.")
        End Sub
    End Class
End Namespace
