Option Explicit On
Option Strict On

Imports System
Imports System.Data
Imports System.Data.SqlClient

Namespace RestaurantPOS14.Tables
    Public NotInheritable Class TableDeletion
        ' Keep the parent key: legacy foreign keys can cascade into reservations/history.
        ' Existing table selectors already restrict new orders to Status='Activate'.
        Public Const VisibleStatusSql As String = "R_Table.Status <> N'Deleted'"
        Public Const BillingStatusSql As String = "R_Table.Status IN (N'Activate',N'Deleted')"

        Private Sub New()
        End Sub

        Public Shared Function Delete(connection As SqlConnection, tableName As String, actor As String) As Boolean
            If connection Is Nothing Then Throw New ArgumentNullException(NameOf(connection))
            tableName = If(tableName, String.Empty).TrimEnd()
            actor = If(actor, String.Empty).Trim()
            If String.IsNullOrWhiteSpace(tableName) OrElse tableName.Length > 30 Then Throw New ArgumentException("Select a valid table to delete.")
            If actor.Length = 0 OrElse actor.Length > 100 Then Throw New ArgumentException("A signed-in user is required.")
            If connection.State <> ConnectionState.Open Then Throw New InvalidOperationException("Open the database connection first.")

            Using transaction = connection.BeginTransaction(IsolationLevel.Serializable)
                Using command As New SqlCommand("UPDATE dbo.R_Table WITH (UPDLOCK) SET Status=N'Deleted' WHERE TableNo=@table AND Status<>N'Deleted'", connection, transaction)
                    command.Parameters.Add("@table", SqlDbType.NVarChar, 30).Value = tableName
                    Dim changed = command.ExecuteNonQuery()
                    If changed = 0 Then
                        transaction.Commit()
                        Return False
                    End If
                    If changed <> 1 Then Throw New InvalidOperationException("The selected table could not be uniquely identified.")
                End Using
                Using audit As New SqlCommand("INSERT INTO dbo.Logs(UserID,Date,Operation) VALUES(@actor,GETDATE(),@operation)", connection, transaction)
                    audit.Parameters.Add("@actor", SqlDbType.NVarChar, 100).Value = actor
                    audit.Parameters.Add("@operation", SqlDbType.NVarChar, 250).Value = "deleted table '" & tableName & "' from selection; existing orders, bills and reservations retained"
                    audit.ExecuteNonQuery()
                End Using
                transaction.Commit()
                Return True
            End Using
        End Function
    End Class
End Namespace
