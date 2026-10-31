Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Data.SqlClient
Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports CrystalDecisions.CrystalReports.Engine
Imports RestaurantPOS14
Imports RestaurantPOS14.Configuration
Imports RestaurantPOS14.Customization

Module AllScreenResourceRegression
    Private Const Flags As BindingFlags = BindingFlags.Instance Or BindingFlags.NonPublic Or BindingFlags.Public Or BindingFlags.IgnoreCase
    Private checks As Integer
    Private paints As Integer
    Private refreshes As Integer

    <DllImport("user32.dll")>
    Private Function GetGuiResources(process As IntPtr, kind As Integer) As Integer
    End Function

    Public Sub Run(connection As SqlConnection, scratch As String)
        TestAllForms(connection.ConnectionString)
        TestDynamicLists(connection, scratch)
        TestKitchen()
        TestThemeAndQr()
        TestDrawing()
        TestReportTemplates()
        Console.WriteLine("PASS|AllScreenResourceRegression|Checks=" & checks & "|Paints=" & paints & "|Refreshes=" & refreshes)
    End Sub

    Private Sub TestAllForms(connectionString As String)
        Dim types = GetType(frmPOS).Assembly.GetTypes().Where(Function(t) t.Namespace = "RestaurantPOS14" AndAlso Not t.IsAbstract AndAlso GetType(Form).IsAssignableFrom(t)).OrderBy(Function(t) t.Name).ToArray()
        Dim baseline As Integer = 0
        Dim skipped As New List(Of String)()
        For pass = 1 To 3
            Dim count As Integer = 0
            For Each type In types
                Dim form As Form = Nothing
                If type = GetType(frmEInvoicePreview) Then
                    form = New frmEInvoicePreview(1, "DIB")
                ElseIf type = GetType(frmCancelUnpaidBill) Then
                    form = New frmCancelUnpaidBill(connectionString, "resource-test")
                ElseIf type.GetConstructor(Type.EmptyTypes) IsNot Nothing Then
                    form = DirectCast(Activator.CreateInstance(type), Form)
                Else
                    If pass = 1 Then skipped.Add(type.Name)
                    Continue For
                End If
                Using form
                    For Each control In Descendants(form)
                        If TypeOf control Is ButtonBase OrElse TypeOf control Is CButtonLib.CButton OrElse TypeOf control Is PictureBox Then Paint(control)
                    Next
                End Using
                count += 1
                If count Mod 40 = 0 Then Console.WriteLine("FORM-PROGRESS|Pass=" & pass & "|Count=" & count)
            Next
            Collect()
            Dim current = GetGuiResources(Process.GetCurrentProcess().Handle, 0)
            If pass = 1 Then baseline = current
            Assert(current <= baseline + 40, "all-form repeated disposal GDI growth: " & baseline & "->" & current)
            Console.WriteLine("FORM-PASS|" & pass & "|Forms=" & count & "|GDI=" & current)
        Next
        Assert(skipped.Count = 0, "every application form covered; skipped=" & String.Join(",", skipped))
    End Sub

    Private Sub TestDynamicLists(connection As SqlConnection, scratch As String)
        Dim item As String
        Using command As New SqlCommand("SELECT TOP 1 RTRIM(Item) FROM Modifiers ORDER BY MIM_ID", connection)
            item = Convert.ToString(command.ExecuteScalar())
        End Using
        For Each name In New String() {"frmModifiersList", "frmModifiersList_AutoPopUp", "frmNotes", "frmNotes1", "frmWaiterList", "frmWalletList", "frmPrinterStatus"}
            Using form = DirectCast(Activator.CreateInstance(GetType(frmPOS).Assembly.GetType("RestaurantPOS14." & name, True)), Form)
                Dim panel As String, method As String
                Select Case name
                    Case "frmModifiersList", "frmModifiersList_AutoPopUp"
                        ControlOf(form, "lblItemName").Text = item
                        panel = "flpModifiers" : method = "FillModifiers"
                    Case "frmNotes", "frmNotes1" : panel = "flpNotes" : method = "Getdata"
                    Case "frmWaiterList" : panel = "flpWaiters" : method = "FillWaiterList"
                    Case "frmWalletList" : panel = "flpWallet" : method = "FillWallet"
                    Case Else
                        panel = "flpPrintersList" : method = "GetPrinterData"
                        Dim combo = DirectCast(ControlOf(form, "cmbPOSPrinters"), ComboBox)
                        For Each printer As String In Drawing.Printing.PrinterSettings.InstalledPrinters
                            combo.Items.Add(printer)
                        Next
                End Select
                For cycle = 1 To 16
                    RefreshPanel(form, panel, Sub() Invoke(form, method))
                Next
            End Using
            Console.WriteLine("LIST-PASS|" & name)
        Next
        ' Use a separate process: the legacy connection bridge is intentionally captured at process startup.
        Dim info As New ProcessStartInfo(Assembly.GetExecutingAssembly().Location) With {
            .Arguments = "CodexResourceLists_20261024_9a8c " & ChrW(34) & scratch & ChrW(34) & " --pizza-quick",
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True}
        Using child = Process.Start(info)
            Dim output = child.StandardOutput.ReadToEndAsync()
            Dim errors = child.StandardError.ReadToEndAsync()
            child.WaitForExit()
            Console.Write(output.Result)
            Assert(child.ExitCode = 0, "synthetic pizza resource test: " & errors.Result)
        End Using
    End Sub

    Public Sub TestPizzaLists()
            For Each name In New String() {"frmPizzaPOS", "frmFreeToppingsList", "frmToppingsList", "frmToppingsList1", "frmPizzaModifiersList", "frmPizzaModifiersList_AutoPopUp"}
                Using form = DirectCast(Activator.CreateInstance(GetType(frmPOS).Assembly.GetType("RestaurantPOS14." & name, True)), Form), sizeButton As New Button With {.Text = "Small"}
                    Dim isModifier = name.Contains("Modifiers")
                    If isModifier Then
                        ControlOf(form, "txtPizzaName").Text = "Resource test pizza"
                        ControlOf(form, "txtPizzaSize").Text = "Small"
                    ElseIf name <> "frmPizzaPOS" AndAlso name <> "frmFreeToppingsList" Then
                        ControlOf(form, "lblPizzaSize").Text = "Small"
                    End If
                    For cycle = 1 To 16
                        If isModifier Then
                            RefreshPanel(form, "flpModifiers", Sub() Invoke(form, "FillModifiers"))
                        ElseIf name = "frmPizzaPOS" Then
                            RefreshPanel(form, "flpPizzaSize", Sub() Invoke(form, "FillPizzaSize"))
                            RefreshPanel(form, "flpPizza", Sub() Invoke(form, "FillPizza"))
                            Dim pizzaSizeButton = ControlOf(form, "flpPizzaSize").Controls(0)
                            RefreshPanel(form, "flpPizza", Sub() Invoke(form, "btnSize_Click", pizzaSizeButton, EventArgs.Empty))
                        Else
                            Dim sizeMethod = If(name = "frmFreeToppingsList", "FillPizzaSize", "FillToppingSize")
                            RefreshPanel(form, "flpToppingSize", Sub() Invoke(form, sizeMethod))
                            RefreshPanel(form, "flpToppings", Sub() Invoke(form, "FillToppings"))
                            sizeButton.Text = If(name = "frmFreeToppingsList", "Small", "Full")
                            RefreshPanel(form, "flpToppings", Sub() Invoke(form, "btnSize_Click", sizeButton, EventArgs.Empty))
                        End If
                    Next
                End Using
                Console.WriteLine("LIST-PASS|" & name)
            Next
        Console.WriteLine("PASS|PizzaResourceRegression|Checks=" & checks & "|Paints=" & paints & "|Refreshes=" & refreshes)
    End Sub

    Private Sub TestKitchen()
        Using kitchen As New frmKDS()
            Dim pageField = GetType(frmKDS).GetField("cardPage", Flags)
            Dim baseGdi As Integer = 0
            For cycle = 1 To 9
                pageField.SetValue(kitchen, If(cycle Mod 3 = 1, 0, If(cycle Mod 3 = 2, Integer.MaxValue, 190)))
                RefreshPanel(kitchen, "flpOrders", Sub() kitchen.GetData())
                Dim cards = ControlOf(kitchen, "flpOrders")
                Assert(cards.Controls.Count <= 24 AndAlso cards.Controls.Count > 0, "kitchen bounds native card count")
                Assert(DirectCast(ControlOf(kitchen, "cmbKOT"), ComboBox).Items.Count = 9099, "all old kitchen tickets remain accessible")
                If cycle = 3 Then
                    Collect()
                    baseGdi = GetGuiResources(Process.GetCurrentProcess().Handle, 0)
                End If
            Next
            Collect()
            Dim final = GetGuiResources(Process.GetCurrentProcess().Handle, 0)
            Assert(final <= baseGdi + 20, "kitchen paging GDI growth " & baseGdi & "->" & final)
            Console.WriteLine("KITCHEN-PASS|Tickets=9099|MaxCards=24|GDI=" & baseGdi & "->" & final)
        End Using
    End Sub

    Private Sub TestThemeAndQr()
        Using form As New Form(), button As New Button(), label As New Label(), table As New CButtonLib.CButton()
            form.Controls.AddRange(New Control() {button, label, table})
            table.Size = New Size(120, 80)
            table.Text = "Table No. : TABLE 10" & Environment.NewLine & "OID : cashier"
            Dim profile As New UiSettings With {.FontSizePoints = 12, .TouchScale = 1}
            For cycle = 1 To 100
                ThemeService.Apply(form, profile)
                Paint(button)
                Paint(table)
            Next
        End Using
        Using preview As New frmEInvoicePreview(1, "DIB")
            Dim picture = DirectCast(preview.GetType().GetField("picQR", Flags).GetValue(preview), PictureBox)
            Dim previous As New Bitmap(32, 32)
            ImageResources.SetPictureImage(picture, previous)
            Invoke(preview, "LoadData")
            Assert(picture.Image Is Nothing, "empty QR row clears stale preview")
            Assert(IsDisposed(previous), "QR refresh releases previous bitmap")
            Dim current As New Bitmap(32, 32)
            ImageResources.SetPictureImage(picture, current)
            preview.Dispose()
            Assert(IsDisposed(current), "QR close releases current bitmap")
        End Using
        Console.WriteLine("THEME-QR-PASS")
    End Sub

    Private Sub TestDrawing()
        Using pos As New frmPOS(), bitmap As New Bitmap(1000, 1000), graphics = Drawing.Graphics.FromImage(bitmap)
            Dim tabs = DirectCast(ControlOf(pos, "TabControl1"), TabControl)
            For Each alignment In New TabAlignment() {TabAlignment.Top, TabAlignment.Bottom, TabAlignment.Left, TabAlignment.Right}
                tabs.Alignment = alignment
                For cycle = 1 To 80
                    graphics.TranslateTransform(3, 4)
                    Using before = graphics.Transform
                        Dim e As New DrawItemEventArgs(graphics, tabs.Font, New Rectangle(0, 0, 200, 40), 0, DrawItemState.Selected)
                        pos.TabControl1_DrawItem(pos, e)
                        Using after = graphics.Transform
                            Assert(before.Elements.SequenceEqual(after.Elements), "tab painting restores caller graphics transform")
                        End Using
                    End Using
                    graphics.ResetTransform()
                Next
            Next
            For cycle = 1 To 8
                Dim e As New Drawing.Printing.PrintPageEventArgs(graphics, New Rectangle(0, 0, 800, 800), New Rectangle(0, 0, 1000, 1000), New Drawing.Printing.PageSettings())
                Invoke(pos, "PrintChecklist_PrintPage", pos, e)
            Next
        End Using
        Console.WriteLine("DRAWING-PASS|Tabs=320|ChecklistPages=8|NoPrinterJobs")
    End Sub

    Private Sub TestReportTemplates()
        Dim types = GetType(frmPOS).Assembly.GetTypes().Where(Function(t) t.Namespace = "RestaurantPOS14" AndAlso Not t.IsAbstract AndAlso GetType(ReportDocument).IsAssignableFrom(t)).ToArray()
        For pass = 1 To 2
            For Each type In types
                Using report = DirectCast(Activator.CreateInstance(type), ReportDocument)
                    Assert(report.ReportDefinition.Sections.Count > 0, "Crystal template load " & type.Name)
                End Using
            Next
            Console.WriteLine("REPORT-PASS|" & pass & "|Templates=" & types.Length)
        Next
    End Sub

    Public Sub RenderReceipts(connection As SqlConnection, scratch As String)
        Dim modes = New String() {"KOT", "TA", "EB"}
        Dim wrappers = New String() {"rptRestaurantPOSFinalBillKOTInvoice", "rptRestaurantPOSTAInvoice", "rptRestaurantPOSEBInvoice"}
        Dim folder = Path.Combine(scratch, "receipts")
        Directory.CreateDirectory(folder)
        For index = 0 To modes.Length - 1
            Dim header = "RestaurantPOS_BillingInfo" & modes(index)
            Dim lines = "RestaurantPOS_OrderedProductBill" & modes(index)
            Dim sql = "SELECT P.*,B.* FROM " & lines & " P INNER JOIN " & header & " B ON P.BillID=B.ID WHERE B.ID=(SELECT MAX(H.ID) FROM " & header & " H INNER JOIN " & lines & " L ON L.BillID=H.ID)"
            Using data As New Data.DataSet(), command As New SqlCommand(sql, connection),
                  adapter As New SqlDataAdapter(command), hotel As New SqlDataAdapter("SELECT * FROM Hotel", connection)
                adapter.Fill(data, header)
                adapter.Fill(data, lines)
                hotel.Fill(data, "Hotel")
                Assert(data.Tables(header).Rows.Count > 0, "customer receipt rows " & modes(index))
                Dim reportType = GetType(frmPOS).Assembly.GetType("RestaurantPOS14." & wrappers(index), True)
                Using report = DirectCast(Activator.CreateInstance(reportType), ReportDocument)
                    report.SetDataSource(data)
                    report.SetParameterValue("p1", String.Empty)
                    Dim path = IO.Path.Combine(folder, modes(index) & ".pdf")
                    report.ExportToDisk(CrystalDecisions.Shared.ExportFormatType.PortableDocFormat, path)
                    Assert(New FileInfo(path).Length > 0, "receipt exported " & modes(index))
                End Using
            End Using
            Console.WriteLine("RECEIPT-PASS|" & modes(index) & "|ExportOnly|NoPrinterJob")
        Next
    End Sub

    Private Sub Configure(connectionString As String, scratch As String)
        Dim defaults = ApplicationSettings.CreateDefaults()
        defaults.Database.ConnectionString = connectionString
        defaults.Database.DefaultCatalog = New SqlConnectionStringBuilder(connectionString).InitialCatalog
        defaults.Paths.MenuImageDirectory = Path.Combine(scratch, "menu")
        defaults.Paths.SecondaryDisplayImageDirectory = Path.Combine(scratch, "slides")
        Dim service As New SettingsService(New ISettingsProvider() {New BuiltInSettingsProvider(defaults)}, Nothing)
        service.Reload()
        GetType(SettingsHost).GetField("_service", BindingFlags.Static Or BindingFlags.NonPublic).SetValue(Nothing, service)
        GetType(SettingsHost).GetField("_runtime", BindingFlags.Static Or BindingFlags.NonPublic).SetValue(Nothing, New RuntimeSettingsProvider())
    End Sub

    Private Sub RefreshPanel(form As Form, panelName As String, refresh As Action)
        Dim panel = ControlOf(form, panelName)
        Dim old = Descendants(panel).ToArray()
        refresh()
        refreshes += 1
        Assert(old.All(Function(control) control.IsDisposed), "refresh releases old tree " & form.GetType().Name)
        Assert(panel.Controls.Count > 0, "non-empty handler tested " & form.GetType().Name)
        For Each control In Descendants(panel)
            If TypeOf control Is ButtonBase OrElse TypeOf control Is CButtonLib.CButton OrElse TypeOf control Is DataGridView Then Paint(control)
        Next
    End Sub

    Private Sub Paint(control As Control)
        If control.Width <= 0 OrElse control.Height <= 0 Then Return
        Using bitmap As New Bitmap(Math.Min(control.Width, 1200), Math.Min(control.Height, 900)), graphics = Drawing.Graphics.FromImage(bitmap)
            Invoke(control, "OnPaint", New PaintEventArgs(graphics, New Rectangle(Point.Empty, bitmap.Size)))
            control.DrawToBitmap(bitmap, New Rectangle(Point.Empty, bitmap.Size))
        End Using
        paints += 1
    End Sub

    Private Function IsDisposed(image As Image) As Boolean
        Try
            Dim width = image.Width
            Return False
        Catch ex As ArgumentException
            Return True
        End Try
    End Function

    Private Iterator Function Descendants(parent As Control) As IEnumerable(Of Control)
        For Each child As Control In parent.Controls
            Yield child
            For Each nested In Descendants(child)
                Yield nested
            Next
        Next
    End Function

    Private Function ControlOf(instance As Object, name As String) As Control
        Dim propertyInfo = instance.GetType().GetProperty(name, Flags)
        If propertyInfo IsNot Nothing Then Return DirectCast(propertyInfo.GetValue(instance, Nothing), Control)
        Dim fieldInfo = instance.GetType().GetField(name, Flags)
        If fieldInfo IsNot Nothing Then Return DirectCast(fieldInfo.GetValue(instance), Control)
        Throw New InvalidOperationException("Control not found: " & instance.GetType().Name & "." & name)
    End Function

    Private Sub Invoke(instance As Object, method As String, ParamArray args As Object())
        instance.GetType().GetMethod(method, Flags).Invoke(instance, args)
    End Sub

    Private Sub Collect()
        GC.Collect()
        GC.WaitForPendingFinalizers()
        GC.Collect()
    End Sub

    Private Sub Assert(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException("FAILED: " & message)
        checks += 1
    End Sub
End Module
