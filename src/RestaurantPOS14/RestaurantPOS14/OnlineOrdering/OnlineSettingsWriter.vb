Option Strict On
Imports System
Imports System.IO
Imports System.Text
Imports Newtonsoft.Json.Linq
Imports RestaurantPOS14.Configuration

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OnlineSettingsWriter
        Private Shared ReadOnly Gate As New Object()
        Public Shared Sub Save(values As JObject)
            If Not ProductEdition.SupportsOnlineOrdering Then Throw New InvalidOperationException("Online ordering requires the Online edition.")
            SyncLock Gate
                Dim file = SettingsHost.TerminalSettingsPath
                Dim root = If(IO.File.Exists(file), JObject.Parse(IO.File.ReadAllText(file)), New JObject())
                JsonSettingsUtility.MergeInto(root, values)
                Directory.CreateDirectory(Path.GetDirectoryName(file))
                Dim temporary = file & "." & Guid.NewGuid().ToString("N") & ".tmp"
                IO.File.WriteAllText(temporary, root.ToString(), New UTF8Encoding(False))
                If IO.File.Exists(file) Then IO.File.Replace(temporary, file, Nothing) Else IO.File.Move(temporary, file)
                SettingsHost.Service.Reload()
            End SyncLock
        End Sub
    End Class
End Namespace
