Option Strict On
Imports System
Imports System.Diagnostics
Imports System.Runtime.InteropServices
Imports System.Threading

Namespace RestaurantPOS14.OnlineOrdering
    ' Every helper belongs to this app instance. Closing/crashing the POS closes
    ' its job handle and Windows terminates these children only.
    Friend NotInheritable Class HostedProcess
        Implements IDisposable
        Private job As IntPtr
        Private disposed As Integer
        Public ReadOnly Child As Process
        <StructLayout(LayoutKind.Sequential)>
        Private Structure BasicLimits
            Public UserTime, JobTime As Long
            Public Flags As UInteger
            Public Minimum, Maximum As UIntPtr
            Public Active As UInteger
            Public Affinity As UIntPtr
            Public Priority, Scheduling As UInteger
        End Structure
        <StructLayout(LayoutKind.Sequential)>
        Private Structure IoCounters
            Public ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes As ULong
        End Structure
        <StructLayout(LayoutKind.Sequential)>
        Private Structure ExtendedLimits
            Public Basic As BasicLimits
            Public Io As IoCounters
            Public ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory As UIntPtr
        End Structure
        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
        Private Shared Function CreateJobObject(attributes As IntPtr, name As String) As IntPtr
        End Function
        <DllImport("kernel32.dll", SetLastError:=True)>
        Private Shared Function SetInformationJobObject(job As IntPtr, kind As Integer, info As IntPtr, length As UInteger) As Boolean
        End Function
        <DllImport("kernel32.dll", SetLastError:=True)>
        Private Shared Function AssignProcessToJobObject(job As IntPtr, process As IntPtr) As Boolean
        End Function
        <DllImport("kernel32.dll")>
        Private Shared Function CloseHandle(handle As IntPtr) As Boolean
        End Function
        Public Sub New(start As ProcessStartInfo)
            job = CreateJobObject(IntPtr.Zero, Nothing)
            If job = IntPtr.Zero Then Throw New InvalidOperationException("Windows could not prepare the ordering service.")
            Dim limits As New ExtendedLimits()
            limits.Basic.Flags = &H2000UI
            Dim size = Marshal.SizeOf(limits), buffer = Marshal.AllocHGlobal(size)
            Try
                Marshal.StructureToPtr(limits, buffer, False)
                If Not SetInformationJobObject(job, 9, buffer, CUInt(size)) Then Throw New InvalidOperationException("Windows could not isolate the ordering service.")
                start.UseShellExecute = False : start.CreateNoWindow = True
                start.RedirectStandardOutput = True : start.RedirectStandardError = True
                Child = New Process With {.StartInfo = start}
                If Not Child.Start() Then Throw New InvalidOperationException("The ordering helper did not start.")
                If Not AssignProcessToJobObject(job, Child.Handle) Then Throw New InvalidOperationException("Windows could not manage the ordering helper safely.")
                ' Drain, but do not persist helper output (tokens/customer data can
                ' appear in upstream diagnostics). UI errors use safe summaries.
                AddHandler Child.OutputDataReceived, Sub(sender, args)
                                                    End Sub
                AddHandler Child.ErrorDataReceived, Sub(sender, args)
                                                   End Sub
                Child.BeginOutputReadLine() : Child.BeginErrorReadLine()
            Catch
                Try
                    If Child IsNot Nothing AndAlso Not Child.HasExited Then Child.Kill()
                Catch ex As InvalidOperationException
                    ' Start may have failed before Windows created a process.
                End Try
                Dispose() : Throw
            Finally
                Marshal.FreeHGlobal(buffer)
            End Try
        End Sub
        Public ReadOnly Property IsRunning As Boolean
            Get
                Return Volatile.Read(disposed) = 0 AndAlso Child IsNot Nothing AndAlso Not Child.HasExited
            End Get
        End Property
        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(disposed, 1) <> 0 Then Return
            Dim handle = Interlocked.Exchange(job, IntPtr.Zero)
            If handle <> IntPtr.Zero Then CloseHandle(handle)
            If Child IsNot Nothing Then
                Try
                    If Not Child.HasExited Then Child.WaitForExit(3000)
                Catch ex As InvalidOperationException
                    ' Nothing was started, or another disposal already completed.
                Finally
                    Child.Dispose()
                End Try
            End If
        End Sub
    End Class
End Namespace
