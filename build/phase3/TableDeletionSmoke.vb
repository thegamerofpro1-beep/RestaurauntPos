Option Explicit On
Option Strict On

Imports System
Imports System.Data.SqlClient
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks
Imports RestaurantPOS14.Configuration
Imports RestaurantPOS14.Tables

Module TableDeletionSmoke
    Private checks As Integer

    Public Sub Main(args As String())
        If args.Length <> 1 Then Throw New ArgumentException("Expected original BlankDBscript.sql path.")
        Dim builder As New SqlConnectionStringBuilder(SettingsHost.Current.Database.ConnectionString)
        builder.InitialCatalog = "master"
        Dim database = "CodexTableDeletion_" & Guid.NewGuid().ToString("N")
        Using master As New SqlConnection(builder.ConnectionString)
            master.Open()
            Execute(master, "CREATE DATABASE [" & database & "]")
        End Using
        Try
            builder.InitialCatalog = database
            Using connection As New SqlConnection(builder.ConnectionString)
                connection.Open()
                Dim source = File.ReadAllText(args(0))
                Dim linked = {"RestaurantPOS_OrderInfoKOT", "RestaurantPOS_OrderedProductBillKOT", "TableLayout", "TableMapping", "TableReservation", "TempRestaurantPOS_OrderedProductBillKOT"}
                For Each name In New String() {"R_Table", "Logs", "RestaurantPOS_BillingInfoKOT"}.Concat(linked)
                    Dim definition = Regex.Match(source, "(?ms)^CREATE TABLE \[dbo\]\.\[" & name & "\]\(.*?(?=^GO\s*$)")
                    Assert(definition.Success, "Original schema missing " & name)
                    Execute(connection, definition.Value)
                Next
                ' Use the real legacy FK rules, including cascading reservation/layout deletes.
                For Each name In linked
                    Dim definition = Regex.Match(source, "(?m)^ALTER TABLE \[dbo\]\.\[" & name & "\].*FOREIGN KEY\(\[TableNo\]\)\r?\nREFERENCES \[dbo\]\.\[R_Table\].*(?:\r?\nON (?:UPDATE|DELETE) CASCADE)*(?=\r?\nGO)")
                    Assert(definition.Success, "Original table FK missing " & name)
                    Execute(connection, definition.Value)
                Next
                SeedTable(connection, "Chef's 台", "Activate")
                SeedTable(connection, "Closed table", "Deactivate")
                SeedTable(connection, "Empty table", "Activate")
                SeedTable(connection, "Rollback", "Activate")
                SeedTable(connection, "Concurrent", "Activate")
                SeedTable(connection, "  Leading space", "Activate")
                Execute(connection, "INSERT INTO RestaurantPOS_OrderInfoKOT(ID,TicketNo,BillDate,TableNo,Operator,KOT_Status,GrandTotal,ODNX) VALUES(1,'KOT-1',GETDATE(),N'Chef''s 台','cashier','Open',25,'1'),(2,'KOT-2',GETDATE(),N'Closed table','cashier','Closed',12,'2')")
                Execute(connection, "INSERT INTO RestaurantPOS_BillingInfoKOT(ID,BillNo,BillDate,GrandTotal,DIB_Status) VALUES(1,'DIB-1',GETDATE(),25,'Unpaid'),(2,'DIB-2',GETDATE(),12,'Paid')")
                For Each name In linked.Where(Function(n) n <> "RestaurantPOS_OrderInfoKOT" AndAlso n <> "TableReservation")
                    Execute(connection, "INSERT INTO [" & name & "](TableNo) VALUES(N'Chef''s 台'),(N'Closed table')")
                Next
                Execute(connection, "INSERT INTO TableReservation(ID,TableNo,CustomerName,Status) VALUES(1,N'Chef''s 台',N'Customer','Reserved'),(2,N'Closed table',N'Old customer','Completed')")
                Dim history = linked.Concat({"RestaurantPOS_BillingInfoKOT"}).ToDictionary(Function(n) n, Function(n) Snapshot(connection, n))
                Dim parentBefore = CStr(Scalar(connection, "SELECT TableNo,FloorNo,BkColor,ShapeX FROM R_Table ORDER BY TableNo FOR XML PATH('row'),ROOT('rows')"))

                Assert(TableDeletion.Delete(connection, "Chef's 台", "cashier"), "Open table deletion failed")
                Assert(TableDeletion.Delete(connection, "Closed table", "cashier"), "Closed/disabled table deletion failed")
                Assert(TableDeletion.Delete(connection, "Empty table", "cashier"), "Empty table deletion failed")
                Assert(TableDeletion.Delete(connection, "  Leading space  ", "cashier"), "Leading-space label or legacy padding was altered")
                Assert(Not TableDeletion.Delete(connection, "Chef's 台", "cashier"), "Duplicate deletion should be harmless")
                Assert(Not TableDeletion.Delete(connection, "Missing", "cashier"), "Missing table should be harmless")
                Assert(CInt(Scalar(connection, "SELECT COUNT(*) FROM R_Table WHERE " & TableDeletion.VisibleStatusSql)) = 2, "Deleted tables remain in management selection")
                Assert(CInt(Scalar(connection, "SELECT COUNT(*) FROM R_Table WHERE Status='Activate'")) = 2, "Deleted tables remain available for new orders")
                Assert(CInt(Scalar(connection, "SELECT COUNT(*) FROM R_Table JOIN RestaurantPOS_OrderInfoKOT O ON O.TableNo=R_Table.TableNo WHERE " & TableDeletion.BillingStatusSql & " AND O.KOT_Status IN ('Open','Served','Prepared')")) = 1, "Retained open orders cannot be billed")
                Assert(CInt(Scalar(connection, "SELECT COUNT(*) FROM Logs")) = 4, "Audit not written exactly once per deletion")
                Assert(CInt(Scalar(connection, "SELECT COUNT(*) FROM R_Table WHERE TableNo=N'Chef''s 台'")) = 1, "Historical parent key was removed")
                Execute(connection, "UPDATE R_Table SET Status='Activate' WHERE TableNo=N'Chef''s 台' AND " & TableDeletion.VisibleStatusSql)
                Assert(CStr(Scalar(connection, "SELECT RTRIM(Status) FROM R_Table WHERE TableNo=N'Chef''s 台'")) = "Deleted", "Stale activation revived a deleted table")
                For Each entry In history
                    Assert(Snapshot(connection, entry.Key) = entry.Value, "Historical rows changed: " & entry.Key)
                Next
                Assert(CStr(Scalar(connection, "SELECT TableNo,FloorNo,BkColor,ShapeX FROM R_Table ORDER BY TableNo FOR XML PATH('row'),ROOT('rows')")) = parentBefore, "Table identity/layout/color changed")
                Console.WriteLine("PASS|OpenClosedEmptyTables|UnicodeAndQuoteLabels|AllSixLegacyForeignKeys|HistoryUnchanged|BillingAccessible|NoDuplicateAudit")

                Execute(connection, "CREATE TRIGGER BlockDeletionAudit ON Logs AFTER INSERT AS BEGIN RAISERROR('Synthetic audit failure',16,1); ROLLBACK TRANSACTION; END")
                Dim failed = False
                Try
                    TableDeletion.Delete(connection, "Rollback", "cashier")
                Catch ex As SqlException
                    failed = True
                End Try
                Assert(failed, "Synthetic audit failure was ignored")
                Assert(CStr(Scalar(connection, "SELECT RTRIM(Status) FROM R_Table WHERE TableNo='Rollback'")) = "Activate", "Failed audit did not roll back table deletion")
                Assert(CInt(Scalar(connection, "SELECT COUNT(*) FROM Logs")) = 4, "Failed transaction left an audit row")
                Execute(connection, "DROP TRIGGER BlockDeletionAudit")
                Console.WriteLine("PASS|AtomicAuditFailureRollback")
            End Using
            Dim attempts = Enumerable.Range(0, 2).Select(Function(index) Task.Run(Function()
                Using connection As New SqlConnection(builder.ConnectionString)
                    connection.Open()
                    Return TableDeletion.Delete(connection, "Concurrent", "cashier")
                End Using
            End Function)).ToArray()
            Task.WaitAll(attempts)
            Assert(attempts.Count(Function(t) t.Result) = 1, "Concurrent deletion succeeded more than once")
            Using connection As New SqlConnection(builder.ConnectionString)
                connection.Open()
                Assert(CInt(Scalar(connection, "SELECT COUNT(*) FROM Logs")) = 5, "Concurrent deletion created duplicate audit rows")
            End Using
            Console.WriteLine("PASS|ConcurrentDeletion|Checks=" & checks & "|32Bit=" & (Not Environment.Is64BitProcess))
        Finally
            SqlConnection.ClearAllPools()
            If Not Regex.IsMatch(database, "\ACodexTableDeletion_[a-f0-9]{32}\z") Then Throw New InvalidOperationException("Unsafe fixture cleanup target")
            builder.InitialCatalog = "master"
            Using master As New SqlConnection(builder.ConnectionString)
                master.Open()
                Execute(master, "DROP DATABASE [" & database & "]")
            End Using
        End Try
    End Sub

    Private Sub SeedTable(connection As SqlConnection, name As String, status As String)
        Using command As New SqlCommand("INSERT INTO R_Table(TableNo,Status,BkColor,FloorNo,ShapeX) VALUES(@name,@status,123,'Ground','Rectangle')", connection)
            command.Parameters.AddWithValue("@name", name)
            command.Parameters.AddWithValue("@status", status)
            command.ExecuteNonQuery()
        End Using
    End Sub

    Private Function Snapshot(connection As SqlConnection, name As String) As String
        Return CStr(Scalar(connection, "SELECT * FROM [" & name & "] ORDER BY 1 FOR XML PATH('row'),ROOT('rows')"))
    End Function

    Private Sub Execute(connection As SqlConnection, sql As String)
        Using command As New SqlCommand(sql, connection)
            command.ExecuteNonQuery()
        End Using
    End Sub

    Private Function Scalar(connection As SqlConnection, sql As String) As Object
        Using command As New SqlCommand(sql, connection)
            Return command.ExecuteScalar()
        End Using
    End Function

    Private Sub Assert(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
        checks += 1
    End Sub
End Module
