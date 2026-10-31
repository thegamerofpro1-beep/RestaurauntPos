Option Strict On
Imports System
Imports System.Data
Imports System.Data.SqlClient
Imports System.Drawing
Imports System.Globalization
Imports System.Windows.Forms
Imports CButtonLib

Namespace RestaurantPOS14.Tables
    Public NotInheritable Class BillingTableButtons
        Public Const PreviewOrders As Integer = 8
        Public Const MaximumCaptionLength As Integer = 256

        Private Sub New()
        End Sub

        Public Shared Function Load(connection As SqlConnection, waiter As String) As DataTable
            ' Never aggregate a table's lifetime ticket history into a DrawString caption.
            ' Only the bounded preview is shortened; billing reads every current item separately.
            Dim sql = "SELECT RTRIM(R_Table.TableNo) AS TableNo,RTRIM(O.Operator) AS Operator,COUNT(*) AS OpenOrderCount," &
                "STUFF((SELECT TOP (8) N', ' + LEFT(RTRIM(P.ODNX),40) " &
                "FROM dbo.RestaurantPOS_OrderInfoKOT P WHERE P.TableNo=R_Table.TableNo " &
                "AND (P.Operator=O.Operator OR (P.Operator IS NULL AND O.Operator IS NULL)) " &
                "AND P.KOT_Status IN ('Open','Served','Prepared') AND P.ODNX IS NOT NULL AND P.ODNX<>N'' " &
                "GROUP BY P.ODNX ORDER BY P.ODNX FOR XML PATH(''),TYPE).value('.','nvarchar(max)'),1,2,N'') AS OrderNumbers " &
                "FROM dbo.R_Table JOIN dbo.RestaurantPOS_OrderInfoKOT O ON O.TableNo=R_Table.TableNo WHERE " &
                TableDeletion.BillingStatusSql & " AND O.KOT_Status IN ('Open','Served','Prepared') " &
                "AND (@waiter IS NULL OR O.Operator=@waiter) GROUP BY R_Table.TableNo,O.Operator ORDER BY R_Table.TableNo,O.Operator"
            Using command As New SqlCommand(sql, connection)
                command.CommandTimeout = Configuration.SettingsHost.Current.Database.CommandTimeoutSeconds
                command.Parameters.Add("@waiter", SqlDbType.NVarChar, 100).Value = If(waiter Is Nothing, CType(DBNull.Value, Object), waiter)
                Dim result As New DataTable()
                Using adapter As New SqlDataAdapter(command)
                    adapter.Fill(result)
                End Using
                Return result
            End Using
        End Function

        Public Shared Function Caption(tableName As String, actor As String, orderNumbers As String, count As Integer) As String
            Dim more = If(count > PreviewOrders, " … (" & count.ToString(CultureInfo.InvariantCulture) & " open)", String.Empty)
            Return "Table No. : " & SingleLine(tableName, 64) & Environment.NewLine &
                "OID : " & SingleLine(actor, 48) & Environment.NewLine & "ODN : " & SingleLine(orderNumbers, 96) & more
        End Function

        Public Shared Function Create(tableName As String, actor As String, orderNumbers As String, count As Integer, waiter As Boolean) As CButton
            Dim button As New CButton()
            Try
                button.Tag = tableName ' Identity is independent of the shortened display text.
                button.Text = Caption(tableName, actor, orderNumbers, count)
                button.Size = New Size(120, 80)
                button.Corners.All = 3
                button.ColorFillBlend = New cBlendItems With {.iColor = New Color() {Color.Crimson, Color.Crimson, Color.Crimson}, .iPoint = New Single() {0, 0.5F, 1}}
                button.TextShadowShow = False
                button.ForeColor = Color.White
                button.UseMnemonic = False
                button.BackColor = Color.Transparent
                button.BorderShow = False
                Customization.ImageResources.SetFont(button, New Font("Segoe UI Semibold", If(waiter, 9.0F, 10.0F), FontStyle.Bold, GraphicsUnit.Point))
                Return button
            Catch
                button.Dispose()
                Throw
            End Try
        End Function

        Private Shared Function SingleLine(value As String, limit As Integer) As String
            Dim text = If(value, String.Empty).Replace(vbCr, " ").Replace(vbLf, " ").Replace(vbTab, " ")
            If text.Length <= limit Then Return text
            Dim length = limit - 1
            If Char.IsHighSurrogate(text(length - 1)) Then length -= 1
            Return text.Substring(0, length) & "…"
        End Function
    End Class
End Namespace
