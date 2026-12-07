Option Strict On
Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Text
Imports System.Threading.Tasks

Namespace RestaurantPOS14.OnlineOrdering
    Public NotInheritable Class OnlineHostingRuntime
        Public Const NgrokDownloadUrl As String = "https://bin.ngrok.com/c/bNyj1mQVY4c/ngrok-v3-stable-windows-amd64.zip"
        Public Shared ReadOnly Property RuntimeDirectory As String
            Get
                Return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "OnlineOrderingRuntime")
            End Get
        End Property
        Public Shared ReadOnly Property UserDirectory As String
            Get
                Return Path.Combine(Path.GetDirectoryName(Configuration.SettingsHost.TerminalSettingsPath), "OrderingSite")
            End Get
        End Property
        Public Shared Function VerifyNgrok(file As String) As Boolean
            If Not IO.File.Exists(file) Then Return False
            Dim shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe")
            Dim start As New ProcessStartInfo(shell) With {.UseShellExecute = False, .CreateNoWindow = True}
            start.EnvironmentVariables("PSModulePath") = Path.Combine(Path.GetDirectoryName(shell), "Modules")
            start.EnvironmentVariables("RPOS_VERIFY_FILE") = Path.GetFullPath(file)
            Dim script = "$s=Get-AuthenticodeSignature -LiteralPath $env:RPOS_VERIFY_FILE; if($s.Status -eq 'Valid' -and $s.SignerCertificate.Subject -match '(?i)\bngrok\b'){exit 0};exit 1"
            start.Arguments = "-NoLogo -NoProfile -NonInteractive -EncodedCommand " & Convert.ToBase64String(Encoding.Unicode.GetBytes(script))
            Using verifier = Process.Start(start)
                If Not verifier.WaitForExit(30000) Then verifier.Kill() : Return False
                Return verifier.ExitCode = 0
            End Using
        End Function
        Public Shared Async Function InstallNgrok() As Task
            If Not Configuration.ProductEdition.SupportsOnlineOrdering Then Throw New InvalidOperationException("Use the Online edition for website hosting.")
            If Not Environment.Is64BitOperatingSystem Then Throw New InvalidOperationException("Website hosting requires 64-bit Windows 10 or 11.")
            Dim tools = Path.Combine(UserDirectory, "tools")
            Directory.CreateDirectory(tools)
            Dim destination = Path.Combine(tools, "ngrok.exe")
            If VerifyNgrok(destination) Then Return
            Dim temporary = Path.Combine(tools, "ngrok-" & Guid.NewGuid().ToString("N") & ".exe")
            Try
                Using http As New HttpClient(OrderingHttp.Handler()) With {.Timeout = TimeSpan.FromMinutes(3)}
                    http.MaxResponseContentBufferSize = 80000000
                    Dim bytes = Await http.GetByteArrayAsync(NgrokDownloadUrl).ConfigureAwait(False)
                    Using buffer As New MemoryStream(bytes), archive As New ZipArchive(buffer, ZipArchiveMode.Read)
                        Dim entry = archive.GetEntry("ngrok.exe")
                        If entry Is Nothing OrElse entry.Length > 80000000 Then Throw New InvalidOperationException("The official ngrok download was not recognised.")
                        Using source = entry.Open(), target = IO.File.Create(temporary)
                            Await source.CopyToAsync(target).ConfigureAwait(False)
                        End Using
                    End Using
                End Using
                If Not VerifyNgrok(temporary) Then Throw New InvalidOperationException("The ngrok download did not pass Windows publisher verification. Install ngrok from its official Microsoft Store page; do not disable Windows protection.")
                IO.File.Copy(temporary, destination, True)
            Finally
                If IO.File.Exists(temporary) Then IO.File.Delete(temporary)
            End Try
        End Function
    End Class
End Namespace
