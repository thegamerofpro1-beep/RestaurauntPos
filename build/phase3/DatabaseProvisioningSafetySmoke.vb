Option Strict On
Option Explicit On
Imports System
Imports System.Data.SqlClient
Imports System.IO
Imports System.Reflection
Imports System.Windows.Forms
Imports RestaurantPOS14
Imports RestaurantPOS14.Configuration

Module DatabaseProvisioningSafetySmoke
    Private checks As Integer

    <STAThread>
    Public Sub Main(args As String())
        If args.Length <> 1 Then Throw New ArgumentException("Expected the original BlankDBscript.sql path.")
        Dim originalScript = File.ReadAllText(args(0))
        Dim existing = "CodexDbGuard_" & Guid.NewGuid().ToString("N")
        Dim fresh = "CodexDbGuard_" & Guid.NewGuid().ToString("N")
        Dim builder As New SqlConnectionStringBuilder With {.DataSource = ".\SQLEXPRESS", .InitialCatalog = "master", .IntegratedSecurity = True, .ConnectTimeout = 10, .Pooling = False}
        Using master As New SqlConnection(builder.ConnectionString)
            master.Open()
            Try
                DatabaseProvisioningSafety.CreateNewOnly(master, existing)
                Execute(master, "USE [" & existing & "]; CREATE TABLE dbo.CustomerHistory(ID int PRIMARY KEY, Note nvarchar(100)); INSERT dbo.CustomerHistory VALUES(7,N'Preserve customer history'); USE master;")
                Dim before = Snapshot(master, existing)
                Refuses(Sub() DatabaseProvisioningSafety.CreateNewOnly(master, existing))
                Assert(Snapshot(master, existing) = before, "Online database identity/state/files changed")
                Assert(History(master, existing) = "Preserve customer history", "Existing rows changed")

                Execute(master, "ALTER DATABASE [" & existing & "] SET OFFLINE WITH ROLLBACK IMMEDIATE")
                Dim offline = Snapshot(master, existing)
                Refuses(Sub() DatabaseProvisioningSafety.CreateNewOnly(master, existing))
                Assert(DatabaseProvisioningSafety.ReadState(master, existing) = "OFFLINE", "Guard brought offline database online")
                Assert(Snapshot(master, existing) = offline, "Offline database identity/state/files changed")
                Execute(master, "ALTER DATABASE [" & existing & "] SET ONLINE")
                Assert(History(master, existing) = "Preserve customer history", "Offline guard changed records")

                Configure(builder.ConnectionString, existing)
                Using form As New frmSqlServerSetting()
                    form.Reset()
                    Assert(GetControl(Of ComboBox)(form, "cmbInstallationType").SelectedIndex = 1, "Upgrade did not default to existing database")
                    Assert(GetControl(Of ComboBox)(form, "cmbServerName").Text = builder.DataSource, "Saved original instance lost")
                    Assert(GetControl(Of ComboBox)(form, "cmbAuthentication").Enabled, "Existing database Windows authentication disabled")
                    Assert(GetControl(Of ComboBox)(form, "cmbAuthentication").SelectedIndex = 0, "Windows authentication changed")
                    Assert(GetControl(Of Control)(form, "btnDemoDB").Text = "Save Setting", "Existing path still offers demo creation by default")
                    File.WriteAllText(Path.Combine(Application.StartupPath, "BlankDBscript.sql"), originalScript)
                    Refuses(Sub() form.CreateBlankDB())
                    Assert(History(master, existing) = "Preserve customer history", "Actual Blank DB path replaced history")
                End Using

                ' Invalid provisioning must retain the new partial database for review, never drop it.
                Configure(builder.ConnectionString, fresh)
                File.WriteAllText(Path.Combine(Application.StartupPath, "BlankDBscript.sql"), "USE [RPOS_DB]" & vbCrLf & "GO" & vbCrLf & "CREATE TABLE dbo.PartialMarker(ID int); INSERT dbo.PartialMarker VALUES(42);" & vbCrLf & "GO" & vbCrLf & "RAISERROR('Synthetic provisioning failure',16,1)")
                Using form As New frmSqlServerSetting()
                    form.Reset()
                    Dim failed = False
                    Try
                        form.CreateBlankDB()
                    Catch ex As Exception
                        failed = True
                    End Try
                    Assert(failed, "Invalid script claimed success")
                End Using
                Assert(DatabaseProvisioningSafety.ReadState(master, fresh) = "ONLINE", "Failed provision deleted the partial database")
                Assert(CInt(Scalar(master, "SELECT ID FROM [" & fresh & "].dbo.PartialMarker")) = 42, "Failed provision removed partial records")
                Refuses(Sub() DatabaseProvisioningSafety.CreateNewOnly(master, fresh))
                DropSynthetic(master, fresh)

                ' A genuinely new catalog still receives the full original schema and additive migrations.
                File.WriteAllText(Path.Combine(Application.StartupPath, "BlankDBscript.sql"), originalScript)
                Using form As New frmSqlServerSetting()
                    form.Reset()
                    Assert(form.CreateBlankDB(), "Fresh installation failed")
                End Using
                builder.InitialCatalog = fresh
                Using connection As New SqlConnection(builder.ConnectionString)
                    connection.Open()
                    Using command = DatabaseMaintenance.CreateDatabaseProvisionedCommand(connection)
                        Assert(Convert.ToInt32(command.ExecuteScalar()) = 1, "Fresh schema failed validation")
                    End Using
                End Using
                Refuses(Sub() DatabaseProvisioningSafety.CreateNewOnly(master, fresh))

                ' SQL credentials remain local and the authentication choice survives reset.
                builder.InitialCatalog = existing
                builder.IntegratedSecurity = False
                builder.UserID = "synthetic_login"
                builder.Password = "synthetic_test_only"
                Configure(builder.ConnectionString, existing)
                Using form As New frmSqlServerSetting()
                    form.Reset()
                    Assert(GetControl(Of ComboBox)(form, "cmbAuthentication").SelectedIndex = 1, "SQL authentication changed")
                    Assert(GetControl(Of TextBox)(form, "txtUserName").Text = builder.UserID, "Saved SQL user lost")
                    Assert(GetControl(Of TextBox)(form, "txtPassword").PasswordChar <> ChrW(0), "Password displayed unmasked")
                End Using
                Console.WriteLine("PASS|DatabaseProvisioningSafety|Checks=" & checks & "|OnlineAndOfflineHistoryPreserved|PartialDatabaseRetained|FreshLegacySchemaProvisioned|UpgradeDefaultsPreserved|x86=" & (Not Environment.Is64BitProcess))
            Finally
                DropSynthetic(master, fresh)
                DropSynthetic(master, existing)
            End Try
        End Using
    End Sub

    Private Sub Configure(connection As String, catalog As String)
        Dim defaults = ApplicationSettings.CreateDefaults()
        defaults.Database.ConnectionString = connection
        defaults.Database.DefaultCatalog = catalog
        defaults.Database.CommandTimeoutSeconds = 30
        Dim service As New SettingsService(New ISettingsProvider() {New BuiltInSettingsProvider(defaults)}, Nothing)
        service.Reload()
        GetType(SettingsHost).GetField("_service", BindingFlags.Static Or BindingFlags.NonPublic).SetValue(Nothing, service)
        GetType(SettingsHost).GetField("_runtime", BindingFlags.Static Or BindingFlags.NonPublic).SetValue(Nothing, New RuntimeSettingsProvider())
    End Sub

    Private Function GetControl(Of T As Control)(form As Form, name As String) As T
        Return DirectCast(form.GetType().GetProperty(name, BindingFlags.Public Or BindingFlags.NonPublic Or BindingFlags.Instance).GetValue(form), T)
    End Function

    Private Sub Refuses(action As Action)
        Dim blocked = False
        Try
            action()
        Catch ex As InvalidOperationException When ex.Message.Contains("cannot delete or replace")
            blocked = True
        End Try
        Assert(blocked, "Existing database creation was not blocked")
    End Sub

    Private Function Snapshot(master As SqlConnection, name As String) As String
        Using command As New SqlCommand("SELECT d.database_id,d.create_date,d.state_desc,d.user_access_desc,f.file_id,f.physical_name FROM sys.databases d JOIN sys.master_files f ON d.database_id=f.database_id WHERE d.name=@name ORDER BY f.file_id FOR XML PATH('file'),ROOT('database')", master)
            command.Parameters.AddWithValue("@name", name)
            Return CStr(command.ExecuteScalar())
        End Using
    End Function

    Private Function History(master As SqlConnection, name As String) As String
        Return CStr(Scalar(master, "SELECT Note FROM [" & name & "].dbo.CustomerHistory WHERE ID=7"))
    End Function

    Private Function Scalar(master As SqlConnection, sql As String) As Object
        Using command As New SqlCommand(sql, master)
            command.CommandTimeout = 60
            Return command.ExecuteScalar()
        End Using
    End Function

    Private Sub Execute(master As SqlConnection, sql As String)
        Using command As New SqlCommand(sql, master)
            command.CommandTimeout = 60
            command.ExecuteNonQuery()
        End Using
    End Sub

    Private Sub DropSynthetic(master As SqlConnection, name As String)
        If Not System.Text.RegularExpressions.Regex.IsMatch(name, "^CodexDbGuard_[a-f0-9]{32}$") Then Throw New InvalidOperationException("Refusing cleanup outside synthetic fixture")
        If DatabaseProvisioningSafety.ReadState(master, name).Length = 0 Then Return
        Execute(master, "ALTER DATABASE [" & name & "] SET ONLINE; ALTER DATABASE [" & name & "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" & name & "]")
    End Sub

    Private Sub Assert(condition As Boolean, description As String)
        checks += 1
        If Not condition Then Throw New InvalidOperationException(description)
    End Sub
End Module
