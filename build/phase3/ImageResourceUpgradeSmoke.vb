Option Explicit On
Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Data
Imports System.Data.SqlClient
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Security.Cryptography
Imports System.Text
Imports System.Windows.Forms
Imports RestaurantPOS14
Imports RestaurantPOS14.Configuration
Imports RestaurantPOS14.Customization

Module ImageResourceUpgradeSmoke
    Private checks As Integer
    Private fixture As String
    Private scratch As String

    Private Class Snapshot
        Public Table As String
        Public Columns As String()
        Public Rows As Long
        Public Digest As String
    End Class

    <STAThread>
    Public Sub Main(args As String())
        Try
            If args.Length < 2 OrElse args.Length > 3 Then Throw New ArgumentException("Expected isolated fixture database and scratch directory; optional --tables-only.")
            If args.Length = 3 AndAlso Not New String() {"--tables-only", "--tables-quick", "--verify-table-snapshot", "--screens-quick", "--screens-only", "--pizza-quick", "--receipts-only"}.Contains(args(2)) Then Throw New ArgumentException("Unknown regression mode.")
            fixture = args(0)
            Dim syntheticPizza = args.Length = 3 AndAlso args(2) = "--pizza-quick" AndAlso fixture.StartsWith("CodexResourceLists_", StringComparison.Ordinal)
            If (Not fixture.StartsWith("CodexCustomerUpgrade_", StringComparison.Ordinal) AndAlso Not syntheticPizza) OrElse fixture.Any(Function(c) Not Char.IsLetterOrDigit(c) AndAlso c <> "_"c) Then
                Throw New InvalidOperationException("Refusing to mutate a database that is not an isolated upgrade fixture.")
            End If
            scratch = Path.GetFullPath(args(1))
            Directory.CreateDirectory(scratch)
            Dim builder As New SqlConnectionStringBuilder With {.DataSource = ".\SQLEXPRESS", .InitialCatalog = fixture, .IntegratedSecurity = True, .ConnectTimeout = 10, .ApplicationName = "CodexIsolatedUpgradeRegression"}
            ConfigureIsolatedSettings(builder.ConnectionString)
            Application.EnableVisualStyles()
            If args.Length = 3 Then
                Using connection As New SqlConnection(builder.ConnectionString)
                    connection.Open()
                    If args(2) = "--receipts-only" Then
                        AllScreenResourceRegression.RenderReceipts(connection, scratch)
                        Return
                    End If
                    If args(2) = "--pizza-quick" Then
                        AllScreenResourceRegression.TestPizzaLists()
                        Return
                    End If
                    If args(2) = "--screens-quick" Then
                        AllScreenResourceRegression.Run(connection, scratch)
                        Return
                    End If
                    If args(2) = "--verify-table-snapshot" Then
                        Dim beforeFile = Path.Combine(scratch, "customer-records-before.sha256.txt")
                        Dim beforeLines = File.ReadAllLines(beforeFile)
                        TableResourceRegression.VerifySort(connection)
                        Dim savedSnapshot = CaptureDatabase(connection, Nothing)
                        WriteSnapshots(savedSnapshot, "after")
                        Assert(beforeLines.SequenceEqual(File.ReadAllLines(Path.Combine(scratch, "customer-records-after.sha256.txt"))), "all saved customer row signatures preserved after table regression")
                        Console.WriteLine("PASS|TableRegressionRecordPreservation|Tables=" & savedSnapshot.Count & "|Rows=" & savedSnapshot.Sum(Function(x) x.Rows) & "|32Bit=" & (Not Environment.Is64BitProcess))
                        Return
                    End If
                    If args(2) = "--tables-quick" Then
                        TableResourceRegression.Run(connection)
                        Return
                    End If
                    Dim before = CaptureDatabase(connection, Nothing)
                    WriteSnapshots(before, "before")
                    Console.WriteLine("SNAPSHOT|Tables=" & before.Count & "|Rows=" & before.Sum(Function(x) x.Rows))
                    If args(2) = "--screens-only" Then
                        AllScreenResourceRegression.Run(connection, scratch)
                    Else
                        TableResourceRegression.Run(connection)
                    End If
                    Dim after = CaptureDatabase(connection, before)
                    CompareSnapshots(before, after, "table rendering/selection must not change customer rows")
                    WriteSnapshots(after, "after")
                End Using
                Console.WriteLine("PASS|TableRegressionRecordPreservation|Checks=" & checks & "|32Bit=" & (Not Environment.Is64BitProcess))
                Return
            End If
            TestImages()
            Using connection As New SqlConnection(builder.ConnectionString)
                connection.Open()
                SeedNewerRecords(connection)
                Dim original = CaptureDatabase(connection, Nothing)
                WriteSnapshots(original, "before")
                Console.WriteLine("SNAPSHOT|Tables=" & original.Count & "|Rows=" & original.Sum(Function(x) x.Rows))
                DatabaseMaintenance.EnsureCompatibleSchema(connection)
                CompareSnapshots(original, CaptureDatabase(connection, original), "original columns/rows after upgrade")
                Dim upgraded = CaptureDatabase(connection, Nothing)
                DatabaseMaintenance.EnsureCompatibleSchema(connection)
                CompareSnapshots(upgraded, CaptureDatabase(connection, upgraded), "second upgrade idempotence")
                Console.WriteLine("PASS|CustomerBackupUpgrade|OriginalRecordsUnchanged=True|NewerInvoicePreserved=True|UnknownColumnsPreserved=True|Idempotent=True")
                Dim category As String
                Using command As New SqlCommand("SELECT TOP 1 RTRIM(Category) FROM Dish WHERE MI_Status='Active' GROUP BY Category ORDER BY COUNT(*) DESC", connection)
                    category = Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture)
                End Using
                TestRealMenuHandlers(category)
                CompareSnapshots(upgraded, CaptureDatabase(connection, upgraded), "menu browsing must not change customer rows")
                WriteSnapshots(CaptureDatabase(connection, original), "after")
            End Using
            Console.WriteLine("PASS|ImageResourceUpgradeSmoke|Checks=" & checks & "|32Bit=" & (Not Environment.Is64BitProcess))
        Catch ex As Exception
            Console.Error.WriteLine(ex.ToString())
            Environment.ExitCode = 1
        End Try
    End Sub

    Private Sub ConfigureIsolatedSettings(connectionString As String)
        Dim defaults = ApplicationSettings.CreateDefaults()
        defaults.Database.ConnectionString = connectionString
        defaults.Database.DefaultCatalog = fixture
        defaults.Database.CommandTimeoutSeconds = 30
        defaults.Paths.MenuImageDirectory = Path.Combine(scratch, "menu")
        defaults.Paths.SecondaryDisplayImageDirectory = Path.Combine(scratch, "slides")
        defaults.Paths.ReportOutputDirectory = Path.Combine(scratch, "reports")
        Directory.CreateDirectory(defaults.Paths.MenuImageDirectory)
        Directory.CreateDirectory(defaults.Paths.SecondaryDisplayImageDirectory)
        Dim service As New SettingsService(New ISettingsProvider() {New BuiltInSettingsProvider(defaults)}, Nothing)
        service.Reload()
        GetType(SettingsHost).GetField("_service", BindingFlags.Static Or BindingFlags.NonPublic).SetValue(Nothing, service)
        GetType(SettingsHost).GetField("_runtime", BindingFlags.Static Or BindingFlags.NonPublic).SetValue(Nothing, New RuntimeSettingsProvider())
        Assert(SettingsHost.Current.Database.DefaultCatalog = fixture, "settings point only to fixture")
        Dim rights = GetType(frmPOS).Assembly.GetType("RestaurantPOS14.ModFunc", True)
        rights.GetMethod("ClearUserRightsCache").Invoke(Nothing, Nothing)
        rights.GetField("CachedUserRightsLoaded", BindingFlags.Static Or BindingFlags.NonPublic).SetValue(Nothing, True)
    End Sub

    Private Sub TestImages()
        Dim photo = Path.Combine(scratch, "same-file.jpg")
        Using original As New Bitmap(24, 24)
            original.SetPixel(0, 0, Color.Red)
            ImageResources.SaveJpeg(original, photo)
        End Using
        Using loaded = ImageResources.LoadFile(photo)
            Using exclusive As New FileStream(photo, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
                Assert(exclusive.Length > 0, "detached loader releases source file")
            End Using
            ImageResources.SaveJpeg(loaded, photo)
            Using encoded = Image.FromFile(photo)
                Assert(encoded.RawFormat.Guid = ImageFormat.Jpeg.Guid, "explicit JPEG encoder")
            End Using
            Dim before = File.ReadAllBytes(photo)
            Using locked As New FileStream(photo, FileMode.Open, FileAccess.Read, FileShare.Read)
                Dim rejected = False
                Try
                    ImageResources.SaveJpeg(loaded, photo)
                Catch ex As IOException
                    rejected = True
                End Try
                Assert(rejected, "external lock fails safely")
            End Using
            Assert(before.SequenceEqual(File.ReadAllBytes(photo)), "failed save preserves original bytes")
        End Using
        Assert(Not Directory.GetFiles(scratch, ".rpos-image-*.tmp").Any(), "temporary encoder files cleaned")
        Dim corrupt = Path.Combine(scratch, "corrupt.jpg")
        File.WriteAllBytes(corrupt, New Byte() {1, 2, 3, 4})
        Using fallback As New Bitmap(16, 16)
            Using missing = ImageResources.LoadFileOrFallback(Path.Combine(scratch, "missing.jpg"), fallback),
                  invalid = ImageResources.LoadFileOrFallback(corrupt, fallback)
                Assert(missing.Width = 16 AndAlso invalid.Width = 16, "missing/corrupt file fallback")
            End Using
            Assert(fallback.Width = 16, "shared fallback remains usable")
            Using box As New PictureBox()
                box.Image = fallback
                Dim first = ImageResources.CloneDetached(fallback)
                ImageResources.SetPictureImage(box, first)
                Assert(fallback.Width = 16, "designer/shared image never disposed by replacement")
                ImageResources.SetPictureImage(box, ImageResources.CloneDetached(fallback))
                Assert(IsDisposedImage(first), "old owned picture disposed on replacement")
            End Using
            Using parent As New FlowLayoutPanel()
                Dim child As New Button()
                Dim owned = ImageResources.CloneDetached(fallback)
                ImageResources.SetBackground(child, owned)
                ImageResources.SetFont(child, New Font("Arial", 9))
                parent.Controls.Add(child)
                ImageResources.ClearDynamicControls(parent)
                Assert(child.IsDisposed AndAlso parent.Controls.Count = 0, "dynamic control disposed and removed")
                Assert(IsDisposedImage(owned), "dynamic owned bitmap disposed")
            End Using
            Dim bytes = ImageResources.EncodeJpeg(fallback)
            Using detached = ImageResources.LoadBytesOrNothing(bytes)
                Assert(detached.Width = 16, "database logo/photo detached from memory stream")
                ImageResources.SaveJpeg(detached, Path.Combine(scratch, "blob-roundtrip.jpg"))
            End Using
        End Using
        Assert(ImageResources.LoadBytesOrNothing(DBNull.Value) Is Nothing, "null logo safe")
        Assert(ImageResources.LoadBytesOrNothing(New Byte() {1, 2}) Is Nothing, "corrupt logo safe")
        Console.WriteLine("PASS|Images|SameFileSave|ExternalLockPreservesFile|Fallback|Ownership|BlobRoundtrip")
    End Sub

    Private Function IsDisposedImage(image As Image) As Boolean
        Try
            Dim width = image.Width
            Return False
        Catch ex As ArgumentException
            Return True
        End Try
    End Function

    Private Sub SeedNewerRecords(connection As SqlConnection)
        ' Synthetic additions only in the separately restored fixture; included in the baseline hashes.
        Using command As New SqlCommand("IF OBJECT_ID('dbo.CodexNewerDataSentinel','U') IS NULL BEGIN CREATE TABLE dbo.CodexNewerDataSentinel (Id int NOT NULL PRIMARY KEY, Marker nvarchar(80) NOT NULL); INSERT dbo.CodexNewerDataSentinel VALUES (1,N'Newer records must survive upgrade'); END; IF COL_LENGTH('dbo.Dish','CodexFutureColumn') IS NULL EXEC(N'ALTER TABLE dbo.Dish ADD CodexFutureColumn nvarchar(80) NULL'); EXEC(N'UPDATE TOP(1) dbo.Dish SET CodexFutureColumn=N''Future customer column''');", connection)
            command.ExecuteNonQuery()
        End Using
        Dim columns As New List(Of String)()
        Using command As New SqlCommand("SELECT name FROM sys.columns WHERE object_id=OBJECT_ID('dbo.RestaurantPOS_BillingInfoKOT') AND is_identity=0 AND is_computed=0 ORDER BY column_id", connection), reader = command.ExecuteReader()
            While reader.Read()
                columns.Add(reader.GetString(0))
            End While
        End Using
        Dim selectColumns = columns.Select(Function(c) If(c.Equals("Id", StringComparison.OrdinalIgnoreCase), "(SELECT MAX(Id)+1 FROM dbo.RestaurantPOS_BillingInfoKOT)", If(c.Equals("BillNo", StringComparison.OrdinalIgnoreCase), "N'UPGRADE-TEST'", If(c.Equals("BillDate", StringComparison.OrdinalIgnoreCase), "DATEADD(day,1,BillDate)", Quote(c)))))
        Using command As New SqlCommand("INSERT dbo.RestaurantPOS_BillingInfoKOT (" & String.Join(",", columns.Select(AddressOf Quote)) & ") SELECT TOP 1 " & String.Join(",", selectColumns) & " FROM dbo.RestaurantPOS_BillingInfoKOT ORDER BY Id DESC", connection)
            Assert(command.ExecuteNonQuery() = 1, "simulated newer invoice inserted into fixture")
        End Using
    End Sub

    Private Sub TestRealMenuHandlers(category As String)
        Dim callbacks = New String() {"Button_Click", "ButtonTA_Click", "ButtonEB_Click", "ButtonHD_Click"}
        Dim panels = New String() {"flpItemsKOT", "flpItemsTA", "flpItemsEB", "flpItemsHD"}
        Dim searchCallbacks = New String() {"btnSearch_Click", "Button1_Click_1", "Button3_Click", "Button2_Click_1"}
        Dim searches = New String() {"txtItemsKOT", "txtItemsTA", "txtItemsEB", "txtItemsHD"}
        Using pos As New frmPOS(), button As New CButtonLib.CButton()
            Assert(GetType(frmPOS).GetField("UserBtn", BindingFlags.Instance Or BindingFlags.NonPublic) Is Nothing, "unbounded button root removed")
            ControlOf(Of TextBox)(pos, "txtColoredCustomerDisplay").Text = "No"
            SetField(pos, "C4", 60)
            SetField(pos, "C5", 105)
            SetField(pos, "C6", 9)
            button.Text = category
            For Each imageMode In New String() {"Button Shows Item Name and Rate", "Show Menu Item Image", "Name only"}
                ControlOf(Of TextBox)(pos, "txtSMII").Text = imageMode
                For mode = 0 To 3
                    Dim panel = ControlOf(Of FlowLayoutPanel)(pos, panels(mode))
                    For cycle = 1 To 8
                        Dim old = Descendants(panel).ToArray()
                        GetType(frmPOS).GetMethod(callbacks(mode)).Invoke(pos, New Object() {button, EventArgs.Empty})
                        Assert(panel.Controls.Count = 259, "customer category count " & imageMode & "/" & mode)
                        Assert(old.All(Function(c) c.IsDisposed), "previous category controls disposed")
                    Next
                    Dim previous = Descendants(panel).ToArray()
                    ControlOf(Of TextBox)(pos, searches(mode)).Text = "a"
                    GetType(frmPOS).GetMethod(searchCallbacks(mode)).Invoke(pos, New Object() {pos, EventArgs.Empty})
                    Assert(panel.Controls.Count > 0, "customer search renders " & mode)
                    Assert(previous.All(Function(c) c.IsDisposed), "search releases old category controls")
                    ImageResources.ClearDynamicControls(panel)
                Next
            Next
        End Using
        Console.WriteLine("PASS|RealMenuHandlers|FourModes|ThreeLayouts|96CategoryReloads|12Searches|Missing618Photos")
    End Sub

    Private Iterator Function Descendants(parent As Control) As IEnumerable(Of Control)
        For Each child As Control In parent.Controls
            Yield child
            For Each nested In Descendants(child)
                Yield nested
            Next
        Next
    End Function

    Private Function ControlOf(Of T As Control)(form As Object, name As String) As T
        Dim flags = BindingFlags.Instance Or BindingFlags.NonPublic Or BindingFlags.Public
        Return DirectCast(form.GetType().GetProperty(name, flags).GetValue(form, Nothing), T)
    End Function

    Private Sub SetField(form As Object, name As String, value As Object)
        form.GetType().GetField(name, BindingFlags.Instance Or BindingFlags.NonPublic).SetValue(form, value)
    End Sub

    Private Function Quote(value As String) As String
        Return "[" & value.Replace("]", "]]") & "]"
    End Function

    Private Function CaptureDatabase(connection As SqlConnection, baseline As List(Of Snapshot)) As List(Of Snapshot)
        Dim snapshots As New List(Of Snapshot)()
        If baseline Is Nothing Then
            Using command As New SqlCommand("SELECT name FROM sys.tables WHERE is_ms_shipped=0 AND schema_id=SCHEMA_ID('dbo') AND name<>'POSSchemaMigrations' ORDER BY name", connection), reader = command.ExecuteReader()
                While reader.Read()
                    snapshots.Add(New Snapshot With {.Table = reader.GetString(0)})
                End While
            End Using
            For Each snapshot In snapshots
                Dim columns As New List(Of String)()
                Using command As New SqlCommand("SELECT name FROM sys.columns WHERE object_id=OBJECT_ID(@table) ORDER BY column_id", connection)
                    command.Parameters.AddWithValue("@table", "dbo." & snapshot.Table)
                    Using reader = command.ExecuteReader()
                        While reader.Read()
                            columns.Add(reader.GetString(0))
                        End While
                    End Using
                End Using
                snapshot.Columns = columns.ToArray()
            Next
        Else
            snapshots = baseline.Select(Function(x) New Snapshot With {.Table = x.Table, .Columns = x.Columns}).ToList()
        End If
        For Each snapshot In snapshots
            Dim rowHashes As New List(Of Byte())()
            Using command As New SqlCommand("SELECT " & String.Join(",", snapshot.Columns.Select(AddressOf Quote)) & " FROM dbo." & Quote(snapshot.Table), connection)
                command.CommandTimeout = 180
                Using reader = command.ExecuteReader(), buffer As New MemoryStream(), writer As New BinaryWriter(buffer, Encoding.UTF8, True), rowHash = SHA256.Create()
                    While reader.Read()
                        buffer.SetLength(0)
                        buffer.Position = 0
                        For i = 0 To reader.FieldCount - 1
                            Dim value = reader.GetValue(i)
                            writer.Write(Not Convert.IsDBNull(value))
                            If Convert.IsDBNull(value) Then Continue For
                            writer.Write(value.GetType().FullName)
                            If TypeOf value Is Byte() Then
                                Dim bytes = DirectCast(value, Byte())
                                writer.Write(bytes.Length)
                                writer.Write(bytes)
                            ElseIf TypeOf value Is DateTime Then
                                writer.Write(DirectCast(value, DateTime).Ticks)
                            Else
                                writer.Write(Convert.ToString(value, CultureInfo.InvariantCulture))
                            End If
                        Next
                        writer.Flush()
                        rowHashes.Add(rowHash.ComputeHash(buffer.GetBuffer(), 0, CInt(buffer.Length)))
                    End While
                End Using
            End Using
            rowHashes.Sort(Function(a, b)
                               For i = 0 To a.Length - 1
                                   Dim comparison = a(i).CompareTo(b(i))
                                   If comparison <> 0 Then Return comparison
                               Next
                               Return 0
                           End Function)
            Using tableHash = SHA256.Create()
                For Each hash In rowHashes
                    tableHash.TransformBlock(hash, 0, hash.Length, hash, 0)
                Next
                tableHash.TransformFinalBlock(New Byte() {}, 0, 0)
                snapshot.Digest = BitConverter.ToString(tableHash.Hash).Replace("-", "")
            End Using
            snapshot.Rows = rowHashes.Count
        Next
        Return snapshots
    End Function

    Private Sub CompareSnapshots(expected As List(Of Snapshot), actual As List(Of Snapshot), context As String)
        Assert(expected.Count = actual.Count, context & " table count")
        For Each before In expected
            Dim after = actual.Single(Function(x) x.Table = before.Table)
            Assert(before.Rows = after.Rows AndAlso before.Digest = after.Digest, context & " / " & before.Table)
        Next
    End Sub

    Private Sub WriteSnapshots(snapshots As List(Of Snapshot), suffix As String)
        File.WriteAllLines(Path.Combine(scratch, "customer-records-" & suffix & ".sha256.txt"), snapshots.Select(Function(x) x.Table & "|" & x.Rows & "|" & x.Digest))
    End Sub

    Private Sub Assert(value As Boolean, message As String)
        If Not value Then Throw New InvalidOperationException("FAILED: " & message)
        checks += 1
    End Sub
End Module
