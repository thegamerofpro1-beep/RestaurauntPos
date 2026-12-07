Option Strict On
Imports System
Imports System.Data.SqlClient
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration
Imports RestaurantPOS14.Customization
Imports RestaurantPOS14.Security

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OnlineMenu
        Public Shared Function Read(connection As SqlConnection) As JObject
            Dim ignored As Dictionary(Of String, Byte()) = Nothing
            Return ReadWithAssets(connection, ignored)
        End Function

        Public Shared Function ReadWithAssets(connection As SqlConnection, ByRef images As Dictionary(Of String, Byte())) As JObject
            images = New Dictionary(Of String, Byte())(StringComparer.Ordinal)
            Dim result As New JObject From {{"name", "Restaurant"}, {"address", ""}, {"logoHash", ""}, {"taxType", "Exclusive"}, {"parcelCents", 0}, {"deliveryCents", 0}}
            Using command As New SqlCommand("SELECT TOP(1) HotelName,AddressLine1,AddressLine2,AddressLine3,CurrencyCode,Logo FROM Hotel ORDER BY Id", connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    If reader.Read() Then
                        Dim currency = Convert.ToString(reader(4)).Trim()
                        If currency <> "" AndAlso Not currency.Equals("MYR", StringComparison.OrdinalIgnoreCase) Then Throw New InvalidOperationException("Online ordering currently requires the restaurant currency to be MYR.")
                        result("name") = If(reader.IsDBNull(0), "Restaurant", Convert.ToString(reader(0)).Trim())
                        result("address") = String.Join(", ", New String() {Convert.ToString(reader(1)).Trim(), Convert.ToString(reader(2)).Trim(), Convert.ToString(reader(3)).Trim()}.Where(Function(s) s <> "")).Trim(" "c, ","c)
                        If Not reader.IsDBNull(5) Then
                            Dim logoBytes = TryEncodeThumbnailFromBytes(reader(5), 256, 256)
                            If logoBytes IsNot Nothing Then
                                Dim logoHash = ComputeSha256Hex(logoBytes)
                                result("logoHash") = logoHash
                                If Not images.ContainsKey(logoHash) Then images(logoHash) = logoBytes
                            End If
                        End If
                    End If
                End Using
            End Using
            Using command As New SqlCommand("SELECT TOP(1) TaxType,ParcelCharges FROM OtherSetting ORDER BY ID", connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    If reader.Read() Then
                        result("taxType") = If(Convert.ToString(reader(0)).Trim().Equals("Inclusive", StringComparison.OrdinalIgnoreCase), "Inclusive", "Exclusive")
                        result("parcelCents") = Cents(If(reader.IsDBNull(1), 0D, Convert.ToDecimal(reader(1))))
                    End If
                End Using
            End Using

            Dim tables As New JArray()
            Using command As New SqlCommand("SELECT RTRIM(TableNo) FROM R_Table WHERE Status='Activate' ORDER BY " & TableButtonLayout.NaturalTableOrderSql, connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    While reader.Read()
                        Dim tableNo = Convert.ToString(reader(0)).Trim()
                        If tableNo <> "" Then tables.Add(tableNo)
                    End While
                End Using
            End Using
            result("tables") = tables

            Dim modifiersByDish = ReadModifiers(connection)
            Dim quickNotes = ReadQuickNotes(connection)
            result("quickNotes") = quickNotes

            Dim items As New JArray()
            Dim hasTakeawayPrice As Boolean = False
            Using command As New SqlCommand("SELECT d.DishName,RTRIM(d.Category),d.DIRate,d.TARate,ISNULL(c.ST,0),ISNULL(c.VAT,0),d.Photo FROM Dish d INNER JOIN Category c ON c.CategoryName=d.Category WHERE d.MI_Status='Active' ORDER BY d.DishName", connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    While reader.Read()
                        Dim name = Convert.ToString(reader(0))
                        Dim prices As New JObject()
                        If Not reader.IsDBNull(2) Then prices("dinein") = Cents(Convert.ToDecimal(reader(2)))
                        If Not reader.IsDBNull(3) Then
                            prices("takeaway") = Cents(Convert.ToDecimal(reader(3)))
                            hasTakeawayPrice = True
                        End If
                        Dim sst = Cents(Convert.ToDecimal(reader(4))), service = Cents(Convert.ToDecimal(reader(5)))
                        If sst > 10000 OrElse service > 10000 Then Throw New InvalidOperationException("A category tax percentage is outside 0–100%.")
                        Dim imageHash = ""
                        Dim photoPath = ApplicationPathResolver.GetMenuImagePath(reader(6))
                        If Not String.IsNullOrWhiteSpace(photoPath) AndAlso File.Exists(photoPath) Then
                            Dim encoded = TryEncodeThumbnail(photoPath)
                            If encoded IsNot Nothing Then
                                imageHash = ComputeSha256Hex(encoded)
                                If Not images.ContainsKey(imageHash) Then images(imageHash) = encoded
                            End If
                        End If
                        Dim dishMods As JArray = Nothing
                        If Not modifiersByDish.TryGetValue(name.Trim(), dishMods) Then dishMods = New JArray()
                        items.Add(New JObject From {
                            {"id", StableId(name)},
                            {"name", name},
                            {"category", Convert.ToString(reader(1))},
                            {"prices", prices},
                            {"sstBps", sst},
                            {"serviceBps", service},
                            {"available", True},
                            {"imageHash", imageHash},
                            {"modifiers", dishMods}
                        })
                    End While
                End Using
            End Using

            Dim modes As New JArray()
            If tables.Count > 0 Then modes.Add("dinein")
            If hasTakeawayPrice OrElse items.Count = 0 Then modes.Add("takeaway")
            If modes.Count = 0 Then Throw New InvalidOperationException("Add an active dish or active dine-in table before publishing the online menu.")
            result("modes") = modes
            result("items") = items
            result("version") = StableId(result.ToString(Formatting.None))
            result("staff") = ReadStaff(connection)
            result("tableStatuses") = ReadTableStatuses(connection)
            Return result
        End Function

        Private Shared Function ReadModifiers(connection As SqlConnection) As Dictionary(Of String, JArray)
            Dim map As New Dictionary(Of String, JArray)(StringComparer.OrdinalIgnoreCase)
            Try
                Using command As New SqlCommand("SELECT MIM_ID,RTRIM(ModifierName),RTRIM(Item),ISNULL(Rate,0) FROM Modifiers WHERE ModifierName IS NOT NULL AND Item IS NOT NULL ORDER BY Item,ModifierName,MIM_ID", connection)
                    command.CommandTimeout = 30
                    Using reader = command.ExecuteReader()
                        While reader.Read()
                            Dim modName = Convert.ToString(reader(1)).Trim()
                            Dim dishName = Convert.ToString(reader(2)).Trim()
                            If modName = "" OrElse dishName = "" Then Continue While
                            Dim rate = Cents(Convert.ToDecimal(reader(3)))
                            Dim list As JArray = Nothing
                            If Not map.TryGetValue(dishName, list) Then
                                list = New JArray()
                                map(dishName) = list
                            End If
                            Dim modId = StableId(dishName & vbLf & modName & vbLf & Convert.ToString(reader(0)))
                            list.Add(New JObject From {{"id", modId}, {"name", modName}, {"rateCents", rate}})
                        End While
                    End Using
                End Using
            Catch ex As SqlException
                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online menu modifiers read", ex)
            End Try
            Return map
        End Function

        Private Shared Function ReadQuickNotes(connection As SqlConnection) As JArray
            Dim notes As New JArray()
            Try
                Using command As New SqlCommand("SELECT TOP(30) RTRIM(Notes) FROM NotesMaster WHERE Notes IS NOT NULL AND LTRIM(RTRIM(Notes))<>'' ORDER BY Notes", connection)
                    command.CommandTimeout = 30
                    Using reader = command.ExecuteReader()
                        While reader.Read()
                            Dim note = Convert.ToString(reader(0)).Trim()
                            If note <> "" AndAlso note.Length <= 100 Then notes.Add(note)
                        End While
                    End Using
                End Using
            Catch ex As SqlException
                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online quick notes read", ex)
            End Try
            Return notes
        End Function

        Public Shared Function ReadStaff(connection As SqlConnection) As JArray
            Dim list As New JArray()
            Try
                Using command As New SqlCommand("SELECT RTRIM(UserID),RTRIM(UserType),RTRIM(Password),RTRIM(Name) FROM Registration WHERE RTRIM(Active)='Yes' AND RTRIM(UserType) IN ('Waiter','Admin','Super Admin','Cashier') ORDER BY UserID", connection)
                    command.CommandTimeout = 30
                    Using reader = command.ExecuteReader()
                        While reader.Read()
                            Dim userId = Convert.ToString(reader(0)).Trim()
                            Dim userType = Convert.ToString(reader(1)).Trim()
                            Dim stored = Convert.ToString(reader(2)).Trim()
                            Dim name = Convert.ToString(reader(3)).Trim()
                            If userId = "" OrElse stored = "" Then Continue While
                            Dim pinHash = NormalizeStaffHash(userId, stored)
                            If String.IsNullOrEmpty(pinHash) Then Continue While
                            list.Add(New JObject From {
                                {"userId", userId},
                                {"name", If(name = "", userId, name)},
                                {"userType", If(userType = "", "Waiter", userType)},
                                {"pinHash", pinHash}
                            })
                        End While
                    End Using
                End Using
            Catch ex As SqlException
                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online staff read", ex)
            End Try
            Return list
        End Function

        Private Shared Function NormalizeStaffHash(userId As String, stored As String) As String
            If PinSecurity.IsStrongHash(stored) Then Return stored
            Try
                Dim plain = Encoding.UTF8.GetString(Convert.FromBase64String(stored))
                If String.IsNullOrEmpty(plain) Then Return Nothing
                Using digest = SHA256.Create()
                    Dim seed = digest.ComputeHash(Encoding.UTF8.GetBytes("rpos-staff:" & userId.ToLowerInvariant() & ":" & stored))
                    Dim salt(7) As Byte
                    Array.Copy(seed, 0, salt, 0, 8)
                    Using pbkdf As New Rfc2898DeriveBytes(plain, salt, 100000)
                        Dim derived = pbkdf.GetBytes(24)
                        Return "P1$" & ToCompactBase64(salt) & "$" & ToCompactBase64(derived)
                    End Using
                End Using
            Catch ex As FormatException
                Return Nothing
            End Try
        End Function

        Private Shared Function ToCompactBase64(value As Byte()) As String
            Return Convert.ToBase64String(value).TrimEnd("="c).Replace("+"c, "-"c).Replace("/"c, "_"c)
        End Function

        Public Shared Function ReadTableStatuses(connection As SqlConnection) As JArray
            Dim list As New JArray()
            Dim unpaidTables As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Try
                Using unpaidCmd As New SqlCommand("SELECT DISTINCT RTRIM(k.TableNo) FROM RestaurantPOS_BillingInfoKOT b INNER JOIN RestaurantPOS_OrderedProductBillKOT k ON b.Id=k.BillID WHERE b.DIB_Status='Unpaid' AND k.TableNo IS NOT NULL", connection)
                    unpaidCmd.CommandTimeout = 30
                    Using reader = unpaidCmd.ExecuteReader()
                        While reader.Read()
                            unpaidTables.Add(Convert.ToString(reader(0)).Trim())
                        End While
                    End Using
                End Using
            Catch ex As SqlException
                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online unpaid table check", ex)
            End Try

            Dim sql = "SELECT RTRIM(R_Table.TableNo), RTRIM(ISNULL(R_Table.FloorNo, N'Main')), R_Table.BkColor, " &
                      "ISNULL(SUM(CASE WHEN k.KOT_Status NOT IN ('Closed','Void') THEN k.GrandTotal ELSE 0 END), 0), " &
                      "COUNT(CASE WHEN k.KOT_Status NOT IN ('Closed','Void') THEN 1 END), " &
                      "ISNULL(MAX(CASE WHEN k.KOT_Status NOT IN ('Closed','Void') THEN DATEDIFF(Minute, k.BillDate, GETDATE()) ELSE 0 END), 0), " &
                      "ISNULL(MAX(CASE WHEN k.KOT_Status NOT IN ('Closed','Void') THEN RTRIM(k.Operator) ELSE N'' END), N'') " &
                      "FROM R_Table LEFT JOIN RestaurantPOS_OrderInfoKOT k ON R_Table.TableNo = k.TableNo " &
                      "WHERE R_Table.Status = 'Activate' " &
                      "GROUP BY R_Table.TableNo, R_Table.FloorNo, R_Table.BkColor " &
                      "ORDER BY " & TableButtonLayout.NaturalTableOrderSql
            Using command As New SqlCommand(sql, connection)
                command.CommandTimeout = 30
                Using reader = command.ExecuteReader()
                    While reader.Read()
                        Dim tableNo = Convert.ToString(reader(0)).Trim()
                        If tableNo = "" Then Continue While
                        Dim floor = Convert.ToString(reader(1)).Trim()
                        If floor = "" Then floor = "Main"
                        Dim bkColor = If(reader.IsDBNull(2), 0, Convert.ToInt32(reader(2)))
                        Dim openTotal = Cents(Convert.ToDecimal(reader(3)))
                        Dim openKots = Convert.ToInt32(reader(4))
                        Dim elapsed = Math.Max(0, Convert.ToInt32(reader(5)))
                        Dim op = Convert.ToString(reader(6)).Trim()
                        Dim status As String
                        If unpaidTables.Contains(tableNo) Then
                            status = "billing"
                        ElseIf openKots > 0 OrElse bkColor = Color.Red.ToArgb() Then
                            status = "occupied"
                        Else
                            status = "available"
                        End If
                        list.Add(New JObject From {
                            {"tableNo", tableNo},
                            {"floor", floor},
                            {"status", status},
                            {"openTotalCents", openTotal},
                            {"openKots", openKots},
                            {"elapsedMinutes", elapsed},
                            {"operator", op}
                        })
                    End While
                End Using
            End Using
            Return list
        End Function

        Private Shared Function TryEncodeThumbnail(path As String) As Byte()
            Try
                Using original = ImageResources.LoadFile(path)
                    Return EncodeResizedJpeg(original, 400, 300)
                End Using
            Catch ex As Exception
                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online menu thumbnail " & path, ex)
                Return Nothing
            End Try
        End Function

        Private Shared Function TryEncodeThumbnailFromBytes(raw As Object, maxW As Integer, maxH As Integer) As Byte()
            Try
                Using original = ImageResources.LoadBytesOrNothing(raw)
                    Return EncodeResizedJpeg(original, maxW, maxH)
                End Using
            Catch ex As Exception
                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Online menu logo", ex)
                Return Nothing
            End Try
        End Function

        Private Shared Function EncodeResizedJpeg(original As Bitmap, maxW As Integer, maxH As Integer) As Byte()
            If original Is Nothing Then Return Nothing
            Dim ratio = Math.Min(1.0, Math.Min(CDbl(maxW) / original.Width, CDbl(maxH) / original.Height))
            Dim targetW = Math.Max(1, CInt(Math.Round(original.Width * ratio)))
            Dim targetH = Math.Max(1, CInt(Math.Round(original.Height * ratio)))
            Using thumb As New Bitmap(targetW, targetH, PixelFormat.Format24bppRgb),
                  graphics = Drawing.Graphics.FromImage(thumb),
                  output As New MemoryStream()
                graphics.Clear(Color.White)
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic
                graphics.DrawImage(original, New Rectangle(0, 0, targetW, targetH))
                Dim jpegCodec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(Function(c) c.FormatID = ImageFormat.Jpeg.Guid)
                If jpegCodec IsNot Nothing Then
                    Using encParams As New EncoderParameters(1)
                        encParams.Param(0) = New EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L)
                        thumb.Save(output, jpegCodec, encParams)
                    End Using
                Else
                    thumb.Save(output, ImageFormat.Jpeg)
                End If
                Dim bytes = output.ToArray()
                If bytes.Length > 500000 Then Return Nothing
                Return bytes
            End Using
        End Function

        Private Shared Function ComputeSha256Hex(bytes As Byte()) As String
            Using digest = SHA256.Create()
                Return BitConverter.ToString(digest.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant()
            End Using
        End Function

        Public Shared Function FormatNativeDishName(line As JObject) As String
            Dim baseName = CStr(line("name"))
            Dim mods = TryCast(line("modifiers"), JArray)
            If mods Is Nothing OrElse mods.Count = 0 Then Return baseName
            Dim parts As New List(Of String)()
            For Each m As JObject In mods
                parts.Add(CStr(m("name")) & "(" & CInt(m("quantity")).ToString(CultureInfo.InvariantCulture) & ")")
            Next
            Return baseName & Environment.NewLine & "Add :" & String.Join(Environment.NewLine, parts)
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
            For Each line As JObject In lines
                Dim item As JObject = Nothing
                If Not index.TryGetValue(CStr(line("id")), item) Then Throw New InvalidOperationException("A dish is no longer available. Contact the customer before accepting.")
                Dim qty = CInt(line("quantity"))
                If qty < 1 OrElse qty > 99 Then Throw New InvalidOperationException("Invalid online quantity.")
                quantity += qty
                If item("prices")(mode) Is Nothing Then Throw New InvalidOperationException("A dish is no longer available for this mode.")
                Dim baseRate = CLng(item("prices")(mode))
                Dim modRateSum As Long = 0
                Dim lineMods = TryCast(line("modifiers"), JArray)
                If lineMods IsNot Nothing AndAlso lineMods.Count > 0 Then
                    Dim modIndex As New Dictionary(Of String, JObject)(StringComparer.Ordinal)
                    Dim itemMods = TryCast(item("modifiers"), JArray)
                    If itemMods IsNot Nothing Then
                        For Each m As JObject In itemMods
                            modIndex(CStr(m("id"))) = m
                        Next
                    End If
                    For Each selectedMod As JObject In lineMods
                        Dim mDef As JObject = Nothing
                        If Not modIndex.TryGetValue(CStr(selectedMod("id")), mDef) Then Throw New InvalidOperationException("A selected modifier is no longer available.")
                        Dim mQty = CInt(selectedMod("quantity"))
                        If mQty < 1 OrElse mQty > 20 Then Throw New InvalidOperationException("Invalid modifier quantity.")
                        Dim mRate = CLng(mDef("rateCents"))
                        If CLng(selectedMod("rateCents")) <> mRate OrElse CStr(selectedMod("name")) <> CStr(mDef("name")) Then Throw New InvalidOperationException("Modifier prices differ from the current POS menu.")
                        modRateSum += mRate * mQty
                    Next
                End If
                Dim rate = baseRate + modRateSum
                Dim sst = CLng(item("sstBps")), service = CLng(item("serviceBps"))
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
