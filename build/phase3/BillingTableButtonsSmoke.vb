Option Strict On
Imports System
Imports System.Data
Imports System.Data.SqlClient
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports CButtonLib
Imports RestaurantPOS14.Configuration
Imports RestaurantPOS14.Customization
Imports RestaurantPOS14.Tables

Module BillingTableButtonsSmoke
    Private checks As Integer
    <STAThread>
    Sub Main(args As String())
        If args.Length <> 1 Then Throw New ArgumentException("Expected original BlankDBscript.sql.")
        Dim builder As New SqlConnectionStringBuilder(SettingsHost.Current.Database.ConnectionString)
        Dim database = "CodexBillingButtons_" & Guid.NewGuid().ToString("N")
        builder.InitialCatalog = "master"
        Using master As New SqlConnection(builder.ConnectionString)
            master.Open()
            Execute(master, "CREATE DATABASE [" & database & "]")
        End Using
        Try
            builder.InitialCatalog = database
            Using connection As New SqlConnection(builder.ConnectionString)
                connection.Open()
                Dim schema = File.ReadAllText(args(0))
                For Each name In {"R_Table", "RestaurantPOS_OrderInfoKOT"}
                    Dim definition = Regex.Match(schema, "(?ms)^CREATE TABLE \[dbo\]\.\[" & name & "\]\(.*?(?=^GO\s*$)")
                    Assert(definition.Success, "Original schema missing " & name)
                    Execute(connection, definition.Value)
                Next
                Dim tableName = "Chef's 台" & vbCrLf & "Patio"
                For Each name In {tableName, "Deleted", "Disabled", "Closed only"}
                    Using command As New SqlCommand("INSERT INTO R_Table(TableNo,Status,BkColor) VALUES(@table,@status,123)", connection)
                        command.Parameters.AddWithValue("@table", name)
                        command.Parameters.AddWithValue("@status", If(name = "Deleted", "Deleted", If(name = "Disabled", "Deactivate", "Activate")))
                        command.ExecuteNonQuery()
                    End Using
                Next
                Dim orders As New DataTable()
                orders.Columns.Add("ID", GetType(Integer))
                orders.Columns.Add("TicketNo", GetType(String))
                orders.Columns.Add("BillDate", GetType(DateTime))
                orders.Columns.Add("TableNo", GetType(String))
                orders.Columns.Add("Operator", GetType(String))
                orders.Columns.Add("KOT_Status", GetType(String))
                orders.Columns.Add("ODNX", GetType(String))
                Dim id As Integer = 0
                For index = 1 To 4000
                    id += 1
                    orders.Rows.Add(id, "OLD" & index, DateTime.Today.AddDays(-60), tableName, "cashier", "Closed", "OLD-" & index.ToString("D8"))
                Next
                For index = 1 To 200
                    id += 1
                    Dim status = If(index = 199, "Served", If(index = 200, "Prepared", "Open"))
                    orders.Rows.Add(id, "NEW" & index, DateTime.Today, tableName, "cashier", status, If(index = 1, "A&B<1>", "CURRENT-" & index.ToString("D4")))
                Next
                For Each name In {tableName, "Deleted", "Disabled", "Closed only"}
                    id += 1
                    orders.Rows.Add(id, "EXTRA" & id, DateTime.Today, name, If(name = tableName, "waiter", "cashier"), If(name = "Closed only", "Closed", "Open"), "EXTRA-" & id)
                Next
                Using bulk As New SqlBulkCopy(connection)
                    bulk.DestinationTableName = "RestaurantPOS_OrderInfoKOT"
                    For Each column As DataColumn In orders.Columns
                        bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName)
                    Next
                    bulk.WriteToServer(orders)
                End Using
                Dim before = Snapshot(connection)
                Dim oldCaptionLength As Integer
                Using command As New SqlCommand("SELECT LEN(STUFF((SELECT N', ' + RTRIM(ODNX) FROM RestaurantPOS_OrderInfoKOT WHERE TableNo=@table FOR XML PATH('')),1,2,N''))", connection)
                    command.Parameters.AddWithValue("@table", tableName)
                    oldCaptionLength = Convert.ToInt32(command.ExecuteScalar())
                End Using
                Assert(oldCaptionLength > 32767, "Fixture does not reproduce accumulated historical caption growth")
                Using rows = BillingTableButtons.Load(connection, Nothing)
                    Assert(rows.Rows.Count = 3, "Active/deleted open table/operator groups changed")
                    Assert(rows.Rows.Cast(Of DataRow)().Sum(Function(row) Convert.ToInt32(row("OpenOrderCount"))) = 202, "Preview hid real current orders")
                    For Each row As DataRow In rows.Rows
                        Dim name = Convert.ToString(row("TableNo"))
                        Dim actor = Convert.ToString(row("Operator"))
                        Dim preview = Convert.ToString(row("OrderNumbers"))
                        Assert(Not preview.Contains("OLD-"), "Closed historical tickets leaked into caption")
                        Assert(preview.Split(New String() {", "}, StringSplitOptions.RemoveEmptyEntries).Length <= BillingTableButtons.PreviewOrders, "Preview not bounded")
                        Using button = BillingTableButtons.Create(name, actor, preview, Convert.ToInt32(row("OpenOrderCount")), False)
                            Assert(CStr(button.Tag) = name, "Full table identity was lost")
                            Assert(button.Text.Length <= BillingTableButtons.MaximumCaptionLength, "Caption is too long")
                            ImageResources.SetFont(button, New Font(button.Font, button.Font.Style))
                            Paint(button)
                        End Using
                        If actor = "cashier" AndAlso name = tableName Then
                            Assert(preview.Contains("A&B<1>") AndAlso Not preview.Contains("&amp;"), "XML escaped the visible order number")
                            Assert(Not preview.Contains("EXTRA-"), "Another operator's order leaked into preview")
                        End If
                    Next
                End Using
                Using rows = BillingTableButtons.Load(connection, "waiter")
                    Assert(rows.Rows.Count = 1 AndAlso CStr(rows.Rows(0)("Operator")) = "waiter", "Waiter visibility changed")
                End Using
                Using rows = BillingTableButtons.Load(connection, "unknown")
                    Assert(rows.Rows.Count = 0, "Unknown waiter saw other operators' tables")
                End Using
                Dim huge = New String("1"c, 100000)
                Using button = BillingTableButtons.Create(huge, huge, huge, Integer.MaxValue, True)
                    Assert(button.Text.Length <= BillingTableButtons.MaximumCaptionLength, "Defensive caption limit failed")
                    Assert(CStr(button.Tag) = huge, "Caption truncation corrupted identity")
                    Paint(button)
                End Using
                Assert(Snapshot(connection) = before, "Loading/painting table buttons changed database rows")
                Console.WriteLine("PASS|HistoricalCaptionLength=" & oldCaptionLength & "|PreviewLimit=8|CaptionLimit=256|All202CurrentOrdersRetained|WaiterFilter|DeletedTableBilling|XMLAndUnicodeIdentity|RecordsUnchanged|Checks=" & checks)
            End Using
        Finally
            SqlConnection.ClearAllPools()
            If Not Regex.IsMatch(database, "\ACodexBillingButtons_[a-f0-9]{32}\z") Then Throw New InvalidOperationException("Unsafe fixture cleanup target")
            builder.InitialCatalog = "master"
            Using master As New SqlConnection(builder.ConnectionString)
                master.Open()
                Execute(master, "DROP DATABASE [" & database & "]")
            End Using
        End Try
    End Sub
    Private Function Snapshot(connection As SqlConnection) As String
        Dim result As String = String.Empty
        For Each name In {"R_Table", "RestaurantPOS_OrderInfoKOT"}
            Using command As New SqlCommand("SELECT * FROM [" & name & "] ORDER BY 1 FOR XML PATH('row'),ROOT('rows')", connection)
                result &= Convert.ToString(command.ExecuteScalar())
            End Using
        Next
        Return result
    End Function
    Private Sub Paint(button As CButton)
        Using bitmap As New Bitmap(button.Width, button.Height), graphics = Drawing.Graphics.FromImage(bitmap)
            GetType(CButton).GetMethod("OnPaint", BindingFlags.Instance Or BindingFlags.NonPublic).Invoke(button, New Object() {New PaintEventArgs(graphics, button.ClientRectangle)})
        End Using
    End Sub
    Private Sub Execute(connection As SqlConnection, sql As String)
        Using command As New SqlCommand(sql, connection)
            command.ExecuteNonQuery()
        End Using
    End Sub
    Private Sub Assert(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
        checks += 1
    End Sub
End Module
