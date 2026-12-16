using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace Sage.Desktop;

internal sealed class SingleInstance : IDisposable
{
    private readonly string name = "Sage.M1A." + WindowsIdentity.GetCurrent().User!.Value.Replace('-', '_');
    private readonly Mutex mutex;
    private readonly CancellationTokenSource stop = new();
    internal bool IsPrimary { get; }
    internal SingleInstance()
    {
        mutex = new Mutex(false, "Local\\" + name);
        try { IsPrimary = mutex.WaitOne(0); } catch (AbandonedMutexException) { IsPrimary = true; }
    }
    internal async Task SignalAsync(byte command = 1)
    {
        try { using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly); await pipe.ConnectAsync(2000); await pipe.WriteAsync(new byte[] { command }); }
        catch (Exception e) when (e is IOException or TimeoutException) { }
    }
    internal async Task ListenAsync(Action restore, Action exitLocked)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop.Token);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); timeout.CancelAfter(2000);
                var b = new byte[2]; var count = await pipe.ReadAsync(b, timeout.Token);
                if (count == 1 && b[0] == 1) restore();
                if (count == 1 && b[0] == 2) exitLocked();
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
        }
    }
    public void Dispose() { stop.Cancel(); if (IsPrimary) mutex.ReleaseMutex(); mutex.Dispose(); }
}
