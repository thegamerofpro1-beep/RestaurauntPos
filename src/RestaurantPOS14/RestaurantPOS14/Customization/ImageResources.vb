Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Namespace RestaurantPOS14.Customization
    ''' <summary>Owns detached images/fonts created by the application, never shared designer resources.</summary>
    Public NotInheritable Class ImageResources
        Private NotInheritable Class OwnedResources
            Public Picture As Image
            Public Background As Image
            Public Font As Font
        End Class

        Private Shared ReadOnly Owners As New ConditionalWeakTable(Of Control, OwnedResources)()
        Private Shared ReadOnly ReportedFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Private Const MaximumPixels As Long = 25000000

        Private Sub New()
        End Sub

        Public Shared Function CloneDetached(source As Image) As Bitmap
            If source Is Nothing Then Return Nothing
            If source.Width <= 0 OrElse source.Height <= 0 OrElse CLng(source.Width) * source.Height > MaximumPixels Then
                Throw New InvalidDataException("The image is too large. Choose an image smaller than 25 megapixels.")
            End If
            Dim copy As New Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb)
            Try
                Using graphics = Drawing.Graphics.FromImage(copy)
                    graphics.DrawImage(source, New Rectangle(0, 0, copy.Width, copy.Height))
                End Using
                Return copy
            Catch
                copy.Dispose()
                Throw
            End Try
        End Function

        Public Shared Function LoadFile(path As String) As Bitmap
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("Select an image file first.", NameOf(path))
            Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete),
                  source = Image.FromStream(stream, False, True)
                Return CloneDetached(source)
            End Using
        End Function

        Public Shared Function LoadFileOrFallback(path As String, fallback As Image) As Bitmap
            If Not String.IsNullOrWhiteSpace(path) Then
                Try
                    Return LoadFile(path)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                            TypeOf ex Is ArgumentException OrElse TypeOf ex Is ExternalException OrElse
                                            TypeOf ex Is OutOfMemoryException
                    ' GDI+ reports some malformed image formats as OutOfMemoryException.
                    ReportImageFailure(path, ex)
                End Try
            End If
            Return CloneDetached(fallback)
        End Function

        Public Shared Function LoadBytesOrNothing(value As Object) As Bitmap
            If value Is Nothing OrElse Convert.IsDBNull(value) Then Return Nothing
            Dim bytes = TryCast(value, Byte())
            If bytes Is Nothing OrElse bytes.Length = 0 Then Return Nothing
            Try
                Using stream As New MemoryStream(bytes, False), source = Image.FromStream(stream, False, True)
                    Return CloneDetached(source)
                End Using
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is ExternalException OrElse
                                        TypeOf ex Is OutOfMemoryException OrElse TypeOf ex Is IOException
                ReportImageFailure("database image", ex)
                Return Nothing
            End Try
        End Function

        Public Shared Function EncodeJpeg(source As Image) As Byte()
            If source Is Nothing Then Throw New InvalidOperationException("Select a valid image before saving.")
            Using detached = CloneDetached(source), output As New MemoryStream()
                ' Flatten transparency onto white for JPEG instead of producing a black background.
                Using bitmap As New Bitmap(detached.Width, detached.Height, PixelFormat.Format24bppRgb),
                      graphics = Drawing.Graphics.FromImage(bitmap)
                    graphics.Clear(Color.White)
                    graphics.DrawImage(detached, New Rectangle(0, 0, bitmap.Width, bitmap.Height))
                    bitmap.Save(output, ImageFormat.Jpeg)
                End Using
                Return output.ToArray()
            End Using
        End Function

        Public Shared Sub SaveJpeg(source As Image, path As String)
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("The item has no image filename. Save the item details first.", NameOf(path))
            Dim bytes = EncodeJpeg(source)
            Dim destination = IO.Path.GetFullPath(path)
            Dim directory = IO.Path.GetDirectoryName(destination)
            IO.Directory.CreateDirectory(directory)
            Dim temporary = IO.Path.Combine(directory, ".rpos-image-" & Guid.NewGuid().ToString("N") & ".tmp")
            Try
                Using file As New FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                    file.Write(bytes, 0, bytes.Length)
                    file.Flush(True)
                End Using
                If IO.File.Exists(destination) Then
                    IO.File.Replace(temporary, destination, Nothing)
                Else
                    IO.File.Move(temporary, destination)
                End If
            Catch ex As Exception
                Diagnostics.ApplicationDiagnostics.ReportNonFatal("Save item image", ex)
                Throw New IOException("The image could not be saved. The previous file was kept. Check folder access and close other programs using the image.", ex)
            Finally
                If IO.File.Exists(temporary) Then
                    Try
                        IO.File.Delete(temporary)
                    Catch ex As IOException
                        Diagnostics.ApplicationDiagnostics.ReportNonFatal("Remove temporary item image", ex)
                    End Try
                End If
            End Try
        End Sub

        Public Shared Sub SetPictureImage(control As PictureBox, image As Image)
            If control Is Nothing Then
                If image IsNot Nothing Then image.Dispose()
                Throw New ArgumentNullException(NameOf(control))
            End If
            Dim resources = GetOwner(control)
            Dim old = resources.Picture
            control.Image = image
            resources.Picture = image
            If old IsNot Nothing AndAlso Not Object.ReferenceEquals(old, image) Then old.Dispose()
        End Sub

        Public Shared Sub SetBackground(control As Control, image As Image, Optional takeOwnership As Boolean = True)
            Dim resources = GetOwner(control)
            Dim old = resources.Background
            control.BackgroundImage = image
            resources.Background = If(takeOwnership, image, Nothing)
            If old IsNot Nothing AndAlso Not Object.ReferenceEquals(old, image) Then old.Dispose()
        End Sub

        Public Shared Sub SetFont(control As Control, font As Font)
            Dim resources = GetOwner(control)
            Dim old = resources.Font
            control.Font = font
            ' WinForms may retain its current Font when the new Font has equal values.
            ' Own the instance actually accepted, not an unused equal replacement.
            ' In particular, never dispose the retained live font or an inherited font.
            Dim actual = control.Font
            resources.Font = If(Object.ReferenceEquals(actual, font), font,
                                If(Object.ReferenceEquals(actual, old), old, Nothing))
            If old IsNot Nothing AndAlso Not Object.ReferenceEquals(old, actual) Then old.Dispose()
            If font IsNot Nothing AndAlso Not Object.ReferenceEquals(font, actual) AndAlso
                Not Object.ReferenceEquals(font, old) Then font.Dispose()
        End Sub

        Public Shared Sub ClearDynamicControls(parent As Control)
            If parent Is Nothing Then Return
            parent.SuspendLayout()
            Try
                While parent.Controls.Count > 0
                    Dim child = parent.Controls(0)
                    ' Dispose recursively removes the control and releases registered image/font owners.
                    child.Dispose()
                    If parent.Controls.Contains(child) Then parent.Controls.Remove(child)
                End While
            Finally
                parent.ResumeLayout(False)
            End Try
        End Sub

        Private Shared Function GetOwner(control As Control) As OwnedResources
            If control Is Nothing Then Throw New ArgumentNullException(NameOf(control))
            Return Owners.GetValue(control, Function(key)
                                                AddHandler key.Disposed, AddressOf ReleaseResources
                                                Return New OwnedResources()
                                            End Function)
        End Function

        Private Shared Sub ReleaseResources(sender As Object, e As EventArgs)
            Dim control = DirectCast(sender, Control)
            Dim resources As OwnedResources = Nothing
            If Not Owners.TryGetValue(control, resources) Then Return
            Owners.Remove(control)
            RemoveHandler control.Disposed, AddressOf ReleaseResources
            If resources.Picture IsNot Nothing Then resources.Picture.Dispose()
            If resources.Background IsNot Nothing AndAlso Not Object.ReferenceEquals(resources.Background, resources.Picture) Then resources.Background.Dispose()
            If resources.Font IsNot Nothing Then resources.Font.Dispose()
        End Sub

        Private Shared Sub ReportImageFailure(path As String, ex As Exception)
            SyncLock ReportedFiles
                ' A restored database may reference hundreds of unavailable photos. Bound diagnostics.
                If ReportedFiles.Count >= 512 OrElse Not ReportedFiles.Add(path) Then Return
            End SyncLock
            Diagnostics.ApplicationDiagnostics.ReportNonFatal("Load image " & path, ex)
        End Sub
    End Class
End Namespace
