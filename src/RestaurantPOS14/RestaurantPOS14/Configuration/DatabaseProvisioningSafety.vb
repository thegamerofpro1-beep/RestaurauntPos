Option Strict On
Imports System
Imports System.Data
Imports System.Data.SqlClient

Namespace RestaurantPOS14.Configuration
    Public NotInheritable Class DatabaseProvisioningSafety
        Private Sub New()
        End Sub

        Public Shared Function ReadState(master As SqlConnection, catalog As String) As String
            If master Is Nothing Then Throw New ArgumentNullException(NameOf(master))
            If master.State <> ConnectionState.Open Then Throw New InvalidOperationException("Open the SQL master connection first.")
            If String.IsNullOrWhiteSpace(catalog) OrElse catalog.Length > 128 Then Throw New ArgumentException("A valid database name is required.")
            Using command As New SqlCommand("SELECT state_desc FROM sys.databases WHERE name=@catalog", master)
                command.Parameters.Add("@catalog", SqlDbType.NVarChar, 128).Value = catalog
                command.CommandTimeout = 15
                Return Convert.ToString(command.ExecuteScalar())
            End Using
        End Function

        Public Shared Sub CreateNewOnly(master As SqlConnection, catalog As String)
            Dim state = ReadState(master, catalog)
            If state.Length > 0 Then Throw ExistingDatabase(catalog, state, Nothing)
            Using permission As New SqlCommand("SELECT ISNULL(HAS_PERMS_BY_NAME(NULL,NULL,'CREATE ANY DATABASE'),0)", master)
                If Convert.ToInt32(permission.ExecuteScalar()) <> 1 Then Throw New UnauthorizedAccessException("This SQL login cannot create a new database. No database has been changed.")
            End Using
            Using command As New SqlCommand("CREATE DATABASE " & New SqlCommandBuilder().QuoteIdentifier(catalog) & ";", master)
                command.CommandTimeout = 120
                Try
                    command.ExecuteNonQuery()
                Catch ex As SqlException When ex.Number = 1801
                    ' Another terminal may have created it after our metadata check.
                    Throw ExistingDatabase(catalog, "already created by another connection", ex)
                End Try
            End Using
        End Sub

        Private Shared Function ExistingDatabase(catalog As String, state As String, inner As Exception) As InvalidOperationException
            Return New InvalidOperationException("Database '" & catalog & "' already exists (" & state & "). " &
                "Create/Blank DB cannot delete or replace it. Choose 'Use an existing database' and verify the original SQL instance. " &
                "If files are unavailable, stop and check the database and latest backup before recovery. No existing database has been changed.", inner)
        End Function
    End Class
End Namespace
