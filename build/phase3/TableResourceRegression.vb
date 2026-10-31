Option Explicit On
Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Data.SqlClient
Imports System.Diagnostics
Imports System.Drawing
Imports System.Linq
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports CButtonLib
Imports RestaurantPOS14
Imports RestaurantPOS14.Customization

Module TableResourceRegression
    Private checks As Integer
    Private paints As Integer
    Private reloads As Integer
    Private Const Flags As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic Or BindingFlags.Public

    <DllImport("user32.dll")>
    Private Function GetGuiResources(process As IntPtr, kind As Integer) As Integer
    End Function

    Public Sub Run(connection As SqlConnection)
        Dim floors As New List(Of String)()
        Using command As New SqlCommand("SELECT DISTINCT RTRIM(FloorNo) FROM R_Table ORDER BY 1", connection), reader = command.ExecuteReader()
            While reader.Read()
                floors.Add(reader.GetString(0))
            End While
        End Using
        Assert(floors.Count > 0, "customer floors present")
        VerifySort(connection)
        TestInvalidLayouts()
        Using flat As New frmTableList(), layout As New frmTableLayout(), available As New frmAvailableTables(),
              assigned As New frmAssignedTablesList_Waiter(), editor As New frmTableLayoutSettings(), pos As New frmPOS(), floorButton As New CButton()
            Dim forms As Form() = {flat, layout, available, assigned, editor, pos}
            For Each form In forms
                Assert(form.GetType().GetField("UserButtons", Flags) Is Nothing, "no retained table-button list " & form.Name)
            Next
            Dim waiter As String
            Using command As New SqlCommand("SELECT TOP 1 RTRIM(UserID) FROM TableMapping GROUP BY UserID ORDER BY COUNT(*) DESC", connection)
                waiter = Convert.ToString(command.ExecuteScalar())
            End Using
            Dim baselineGdi As Integer = 0
            Dim baselineUser As Integer = 0
            For cycle = 1 To 30
                RefreshAndPaint(flat, "flpTableType", Sub() flat.FillFloorNo())
                RefreshAndPaint(layout, "flpTableType", Sub() layout.FillFloorNo())
                For Each floor In floors
                    floorButton.Text = floor
                    Dim expected As Integer
                    Using command As New SqlCommand("SELECT COUNT(*) FROM R_Table WHERE Status='Activate' AND FloorNo=@floor", connection)
                        command.Parameters.AddWithValue("@floor", floor)
                        expected = Convert.ToInt32(command.ExecuteScalar())
                    End Using
                    RefreshAndPaint(flat, "flpTables", Sub() Invoke(flat, "Button_Click", floorButton, EventArgs.Empty), expected)
                    RefreshAndPaint(layout, "pnlTables", Sub() Invoke(layout, "Button_Click", floorButton, EventArgs.Empty), expected)
                    ControlOf(Of ComboBox)(editor, "cmbFloorNo").Text = floor
                    RefreshAndPaint(editor, "pnlTables", Sub() editor.GetData())
                Next
                RefreshAndPaint(available, "flpTables", Sub() available.AvailableTables())
                RefreshAndPaint(assigned, "flpTables", Sub() assigned.Fill(waiter))
                ControlOf(Of Label)(pos, "lblUserType").Text = "Admin"
                RefreshAndPaint(pos, "flpTables", Sub() pos.fillTableNo())
                ControlOf(Of Label)(pos, "lblUserType").Text = "Waiter"
                ControlOf(Of Label)(pos, "lblUserVAL").Text = waiter
                RefreshAndPaint(pos, "flpTables", Sub() pos.fillTableNo())
                If cycle Mod 5 = 0 Then Console.WriteLine("TABLE-CYCLES|" & cycle)
                If cycle = 5 Then
                    GC.Collect()
                    GC.WaitForPendingFinalizers()
                    baselineGdi = GetGuiResources(Process.GetCurrentProcess().Handle, 0)
                    baselineUser = GetGuiResources(Process.GetCurrentProcess().Handle, 1)
                End If
            Next
            GC.Collect()
            GC.WaitForPendingFinalizers()
            Dim finalGdi = GetGuiResources(Process.GetCurrentProcess().Handle, 0)
            Dim finalUser = GetGuiResources(Process.GetCurrentProcess().Handle, 1)
            Console.WriteLine("RESOURCES|GDI=" & baselineGdi & "->" & finalGdi & "|USER=" & baselineUser & "->" & finalUser)
            Assert(finalGdi <= baselineGdi + 20, "GDI handles do not grow with table reloads")
            Assert(finalUser <= baselineUser + 20, "USER handles do not grow with table reloads")
            Assert(ControlOf(Of Control)(flat, "flpTables").Controls.Count > 0, "customer last floor has selectable tables")
            Dim table = DirectCast(ControlOf(Of Control)(flat, "flpTables").Controls(0), CButton)
            Dim expectedTable = table.Text.Split(New String() {Environment.NewLine}, StringSplitOptions.None)(0)
            ' This event only selects a table and reads open-order metadata; no order is saved.
            Invoke(table, "OnClick", EventArgs.Empty)
            Dim project = GetType(frmPOS).Assembly.GetType("RestaurantPOS14.My.MyProject", True)
            Dim myForms = project.GetProperty("Forms", BindingFlags.Static Or BindingFlags.Public Or BindingFlags.NonPublic).GetValue(Nothing, Nothing)
            Dim selectedPos = DirectCast(myForms.GetType().GetProperty("frmPOS").GetValue(myForms, Nothing), frmPOS)
            Assert(ControlOf(Of Label)(selectedPos, "lblTableNo").Text = expectedTable, "table click still selects table for ordering")
            selectedPos.Dispose()
            Dim childDialogs = New String() {"ka1x", "ka2x", "kax"}.Select(Function(name) DirectCast(GetType(frmPOS).GetField(name, Flags).GetValue(pos), Form)).ToArray()
            pos.Dispose()
            Assert(childDialogs.All(Function(form) form.IsDisposed), "POS disposes its retained table dialogs")
        End Using
        Console.WriteLine("PASS|TableResourceRegression|Checks=" & checks & "|Reloads=" & reloads & "|Paints=" & paints & "|MissingLayoutsHandled|SelectionWorks")
    End Sub

    Public Sub VerifySort(connection As SqlConnection)
        Using command As New SqlCommand("WITH R_Table AS (SELECT CAST(N'TABLE 2' AS nchar(30)) AS TableNo UNION ALL SELECT N'TABLE 10' UNION ALL SELECT N'16ERROR' UNION ALL SELECT N'PATIO' UNION ALL SELECT N'99999999999999999999') SELECT RTRIM(TableNo) FROM R_Table ORDER BY " & TableButtonLayout.NaturalTableOrderSql, connection), reader = command.ExecuteReader()
            Dim sorted As New List(Of String)()
            While reader.Read()
                sorted.Add(reader.GetString(0))
            End While
            Assert(sorted.Count = 5 AndAlso sorted.IndexOf("TABLE 2") < sorted.IndexOf("TABLE 10"), "arbitrary legacy labels sort without conversion errors")
        End Using
        Using command As New SqlCommand("SELECT R_Table.TableNo FROM R_Table ORDER BY " & TableButtonLayout.NaturalTableOrderSql, connection), reader = command.ExecuteReader()
            Dim rows As Integer = 0
            While reader.Read()
                rows += 1
            End While
            Assert(rows > 0, "customer fixed-width table labels sort successfully")
        End Using
        Console.WriteLine("PASS|LegacyTableLabelSort|MixedText|NoDigits|LargeNumber|NumericOrder")
    End Sub

    Private Sub TestInvalidLayouts()
        Using button As New CButton()
            TableButtonLayout.Apply(button, DBNull.Value, 0, DBNull.Value, DBNull.Value, Double.NaN, 6)
            Assert(button.Size = New Size(150, 100), "missing/zero size fallback")
            Assert(button.Location = New Point(170, 120), "missing location fallback")
            Assert(button.Font.Size = 13, "invalid font fallback")
            TableButtonLayout.Apply(button, 190, 150, 25, 30, 15, 0)
            Assert(button.Size = New Size(190, 150) AndAlso button.Location = New Point(25, 30) AndAlso button.Font.Size = 15, "valid layout preserved")
            Assert(TableButtonLayout.ResolveShape(DBNull.Value) = CButton.eShape.Rectangle, "missing shape fallback")
            Assert(TableButtonLayout.ResolveShape("Triangle Left") = CButton.eShape.TriangleLeft, "legacy named shape")
            Assert(TableButtonLayout.ResolveShape("0") = CButton.eShape.Ellipse, "legacy numbered shape")
        End Using
    End Sub

    Private Sub RefreshAndPaint(form As Form, panelName As String, refresh As Action, Optional expected As Integer = -1)
        Dim panel = ControlOf(Of Control)(form, panelName)
        Dim old = panel.Controls.Cast(Of Control)().ToArray()
        refresh()
        reloads += 1
        Assert(old.All(Function(child) child.IsDisposed), "old table controls disposed: " & form.GetType().Name)
        If expected >= 0 Then Assert(panel.Controls.Count = expected, "all active customer tables rendered: " & form.GetType().Name)
        For Each button In panel.Controls.OfType(Of CButton)()
            Assert(button.Enabled AndAlso Not button.IsDisposed, "table button remains usable")
            ' Equal font changes used to dispose the Font instance CButton still retained.
            ImageResources.SetFont(button, New Font(button.Font, button.Font.Style))
            Using bitmap As New Bitmap(button.Width, button.Height), graphics = Drawing.Graphics.FromImage(bitmap)
                ' Invoke paint directly as well as DrawToBitmap so paint exceptions cannot turn into a swallowed red cross.
                Invoke(button, "OnPaint", New PaintEventArgs(graphics, New Rectangle(Point.Empty, button.Size)))
                button.DrawToBitmap(bitmap, New Rectangle(Point.Empty, button.Size))
            End Using
            paints += 1
        Next
    End Sub

    Private Function ControlOf(Of T As Control)(instance As Object, name As String) As T
        Return DirectCast(instance.GetType().GetProperty(name, Flags).GetValue(instance, Nothing), T)
    End Function

    Private Sub Invoke(instance As Object, method As String, ParamArray args As Object())
        instance.GetType().GetMethod(method, Flags).Invoke(instance, args)
    End Sub

    Private Sub Assert(value As Boolean, message As String)
        If Not value Then Throw New InvalidOperationException("FAILED: " & message)
        checks += 1
    End Sub
End Module
