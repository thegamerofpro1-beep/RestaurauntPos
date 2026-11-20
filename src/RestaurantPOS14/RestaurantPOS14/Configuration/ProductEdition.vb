Option Strict On

Namespace RestaurantPOS14.Configuration
    Public NotInheritable Class ProductEdition
        Private Sub New()
        End Sub

#If POS_ONLINE_EDITION Then
        Public Const Code As String = "Online"
        Public Const DisplayName As String = "Restaurant POS Online"
        Public Const SupportsOnlineOrdering As Boolean = True
        Public Const SettingsDirectoryName As String = "RestaurantPOS14.Online"
#Else
        Public Const Code As String = "Standard"
        Public Const DisplayName As String = "Restaurant POS Standard"
        Public Const SupportsOnlineOrdering As Boolean = False
        ' Retain the original edition's protected configuration during upgrades.
        Public Const SettingsDirectoryName As String = "RestaurantPOS14"
#End If
    End Class
End Namespace
