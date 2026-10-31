Option Strict On
Imports System
Imports System.Diagnostics
Imports System.Drawing
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports CButtonLib
Imports RestaurantPOS14.Configuration
Imports RestaurantPOS14.Customization

Module ButtonFontLifetimeSmoke
    Private checks As Integer
    Private paints As Integer
    Private ReadOnly Flags As BindingFlags = BindingFlags.Public Or BindingFlags.NonPublic Or BindingFlags.Instance

    <DllImport("user32.dll")>
    Private Function GetGuiResources(process As IntPtr, flags As Integer) As Integer
    End Function

    <STAThread>
    Sub Main()
        TestEqualReplacement()
        TestInheritedFont()
        TestDifferentReplacement()
        TestRepeatedThemeAndPress()
        Console.WriteLine("PASS|ButtonFontLifetime|Checks=" & checks & "|Paints=" & paints & "|32Bit=" & (Not Environment.Is64BitProcess))
    End Sub

    Private Sub TestEqualReplacement()
        Dim retained As New Font("Segoe UI Semibold", 10, FontStyle.Bold)
        Dim unused As New Font("Segoe UI Semibold", 10, FontStyle.Bold)
        Using button As New CButton()
            button.Size = New Size(120, 80)
            button.Text = "Table No. : TABLE 10" & vbCrLf & "OID : cashier" & vbCrLf & "ODN : 1, 2"
            ImageResources.SetFont(button, retained)
            ImageResources.SetFont(button, unused)
            Assert(Object.ReferenceEquals(button.Font, retained), "Equal assignment must retain the actual live font")
            Assert(IsUsable(retained), "Equal font replacement disposed the font still used by CButton")
            Assert(Not IsUsable(unused), "Unused equal replacement leaked")
            ImageResources.SetFont(button, retained)
            Assert(IsUsable(retained), "Same-reference font assignment disposed the active font")
            Paint(button)
        End Using
        Assert(Not IsUsable(retained), "Closing the button leaked its retained font")
        Console.WriteLine("PASS|EqualFontReplacement|SameReference|UnusedFontReleased|RetainedFontReleasedOnClose")
    End Sub

    Private Sub TestInheritedFont()
        Using parent As New Panel(), borrowed As New Font("Segoe UI Semibold", 13, FontStyle.Bold)
            parent.Font = borrowed
            Dim button As New CButton() With {.Text = "Inherited table", .Size = New Size(150, 100)}
            parent.Controls.Add(button)
            Dim unused As New Font(borrowed, borrowed.Style)
            ImageResources.SetFont(button, unused)
            Assert(IsUsable(button.Font), "Inherited font is invalid")
            Assert(Object.ReferenceEquals(button.Font, unused) OrElse Not IsUsable(unused), "Unaccepted inherited-equal replacement leaked")
            Paint(button)
            button.Dispose()
            Assert(IsUsable(borrowed), "Disposing a child disposed its borrowed parent font")
            Assert(Not IsUsable(unused), "Closing the child leaked its supplied font")
        End Using
        Console.WriteLine("PASS|InheritedFontRemainsBorrowed")
    End Sub

    Private Sub TestDifferentReplacement()
        Dim previous As New Font("Arial", 9)
        Dim replacement As New Font("Arial", 14)
        Using button As New CButton() With {.Text = "Changed size", .Size = New Size(150, 100)}
            ImageResources.SetFont(button, previous)
            ImageResources.SetFont(button, replacement)
            Assert(Not IsUsable(previous), "Replaced owned font leaked")
            Assert(IsUsable(button.Font) AndAlso Object.ReferenceEquals(button.Font, replacement), "New font not retained")
            Paint(button)
            ImageResources.SetFont(button, Nothing)
            Assert(Not IsUsable(replacement), "Resetting to inherited font leaked replacement")
            Assert(IsUsable(button.Font), "Reset disposed the shared default font")
            Paint(button)
        End Using
        Console.WriteLine("PASS|DifferentReplacement|ResetToDefault")
    End Sub

    Private Sub TestRepeatedThemeAndPress()
        Using form As New Form(), button As New CButton(), label As New Label(), ordinary As New Button()
            form.Controls.AddRange(New Control() {button, label, ordinary})
            button.Size = New Size(120, 80)
            button.Text = "Table No. : 台 10" & vbCrLf & "OID : cashier" & vbCrLf & "ODN : 42, 43"
            button.TextShadowShow = False
            Dim profile As New UiSettings With {.FontSizePoints = 12, .TouchScale = 1}
            Dim before As Integer = 0
            For cycle = 1 To 2000
                ' Equal assignments dominate, with real font changes as well.
                If cycle Mod 200 = 0 Then profile.FontSizePoints = If(profile.FontSizePoints = 12, 10, 12)
                ThemeService.Apply(form, profile)
                Assert(IsUsable(button.Font) AndAlso IsUsable(label.Font) AndAlso IsUsable(ordinary.Font), "Theme reload disposed a visible control's live font")
                Invoke(button, "OnMouseEnter", EventArgs.Empty)
                Paint(button)
                Invoke(button, "OnMouseDown", New MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0))
                Paint(button)
                Invoke(button, "OnMouseUp", New MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0))
                Invoke(button, "OnMouseLeave", EventArgs.Empty)
                Paint(button)
                If cycle = 100 Then
                    GC.Collect()
                    GC.WaitForPendingFinalizers()
                    before = GetGuiResources(Process.GetCurrentProcess().Handle, 0)
                End If
            Next
            GC.Collect()
            GC.WaitForPendingFinalizers()
            Dim after = GetGuiResources(Process.GetCurrentProcess().Handle, 0)
            Assert(after <= before + 10, "GDI handles grew during repeated theme/press painting")
            Console.WriteLine("PASS|ThemeAndMousePress|Cycles=2000|GDI=" & before & "->" & after)
        End Using
    End Sub

    Private Function IsUsable(font As Font) As Boolean
        Try
            Using bitmap As New Bitmap(100, 60), graphics = Drawing.Graphics.FromImage(bitmap)
                graphics.DrawString("Table 10", font, Brushes.Black, New RectangleF(0, 0, 100, 60))
            End Using
            Return True
        Catch ex As ArgumentException
            Return False
        Catch ex As ExternalException
            Return False
        End Try
    End Function

    Private Sub Paint(button As CButton)
        Using bitmap As New Bitmap(button.Width, button.Height), graphics = Drawing.Graphics.FromImage(bitmap)
            ' Direct OnPaint propagates exceptions that DrawToBitmap/WinForms can mask as a red cross.
            Invoke(button, "OnPaint", New PaintEventArgs(graphics, button.ClientRectangle))
        End Using
        paints += 1
    End Sub

    Private Sub Invoke(instance As Object, method As String, argument As Object)
        instance.GetType().GetMethod(method, Flags).Invoke(instance, New Object() {argument})
    End Sub

    Private Sub Assert(condition As Boolean, message As String)
        If Not condition Then Throw New InvalidOperationException(message)
        checks += 1
    End Sub
End Module
