Option Strict On
Imports System
Imports System.Drawing
Imports System.Globalization
Imports CButtonLib

Namespace RestaurantPOS14.Customization
    ' Legacy databases can have tables without a saved layout. Defaults affect rendering only.
    Public NotInheritable Class TableButtonLayout
        Private Sub New()
        End Sub

        Public Shared ReadOnly Property NaturalTableOrderSql As String
            Get
                ' SQL Server 2008 compatible: ISNUMERIC also accepts values which are not integers.
                Dim firstDigit = "PATINDEX('%[0-9]%', R_Table.TableNo)"
                Dim suffix = "RTRIM(SUBSTRING(R_Table.TableNo, " & firstDigit & ", LEN(R_Table.TableNo)))"
                Return "LEFT(R_Table.TableNo, CASE WHEN " & firstDigit & ">0 THEN " & firstDigit & "-1 ELSE LEN(R_Table.TableNo) END), " &
                    "COALESCE(CONVERT(INT, CASE WHEN " & firstDigit & ">0 AND LEN(" & suffix & ") BETWEEN 1 AND 9 AND " &
                    suffix & " NOT LIKE '%[^0-9]%' THEN " & suffix & " ELSE NULL END), 2147483647), R_Table.TableNo"
            End Get
        End Property

        Public Shared Sub Apply(button As CButton, width As Object, height As Object, x As Object, y As Object, fontSize As Object, index As Integer)
            button.Size = New Size(WholeOrDefault(width, 150, 16, 4096), WholeOrDefault(height, 100, 16, 4096))
            button.Location = New Point(WholeOrDefault(x, 10 + (index Mod 5) * 160, -100000, 100000),
                                        WholeOrDefault(y, 10 + (index \ 5) * 110, -100000, 100000))
            Dim points = NumberOrDefault(fontSize, 13, 1, 200)
            ImageResources.SetFont(button, New Font("Segoe UI Semibold", CSng(points), FontStyle.Bold, GraphicsUnit.Point))
        End Sub

        Public Shared Function ResolveShape(value As Object) As CButton.eShape
            Select Case Convert.ToString(value, CultureInfo.InvariantCulture).Trim()
                Case "0", "Ellipse" : Return CButton.eShape.Ellipse
                Case "2", "Triangle Up" : Return CButton.eShape.TriangleUp
                Case "3", "Triangle Down" : Return CButton.eShape.TriangleDown
                Case "4", "Triangle Left" : Return CButton.eShape.TriangleLeft
                Case "5", "Triangle Right" : Return CButton.eShape.TriangleRight
                Case Else : Return CButton.eShape.Rectangle
            End Select
        End Function

        Private Shared Function WholeOrDefault(value As Object, fallback As Integer, minimum As Integer, maximum As Integer) As Integer
            Return CInt(Math.Round(NumberOrDefault(value, fallback, minimum, maximum)))
        End Function

        Private Shared Function NumberOrDefault(value As Object, fallback As Double, minimum As Double, maximum As Double) As Double
            Dim number As Double
            If value Is Nothing OrElse Convert.IsDBNull(value) OrElse
                Not Double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, number) OrElse
                Double.IsNaN(number) OrElse Double.IsInfinity(number) OrElse number < minimum OrElse number > maximum Then Return fallback
            Return number
        End Function
    End Class
End Namespace
