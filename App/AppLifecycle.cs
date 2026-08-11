using System.IO;
using System.IO.Pipes;
using System.Windows.Threading;

namespace CanvasApp.Wpf.Runtime;

public sealed class AppLifecycle : IDisposable
{
    private const string MutexName = "Local\\CanvasApp.Wpf.Session.v2";
    private const string PipeName = "CanvasApp.Wpf.Activation.v2";

    private Mutex? _mutex;
    private CancellationTokenSource? _cancellation;

    public event EventHandler? ActivationRequested;

    public bool TryBecomePrimary(Dispatcher dispatcher)
    {
        // Open the named mutex without waiting. A second launch must notify
        // the primary instance and exit; it must never become a hidden
        // background process waiting for ownership.
        _mutex = new Mutex(initiallyOwned: false, MutexName, out var createdNew);
        if (!createdNew)
        {
            _mutex.Dispose();
            _mutex = null;
            NotifyPrimaryInstance();
            return false;
        }

        if (!_mutex.WaitOne(0))
        {
            _mutex.Dispose();
            _mutex = null;
            NotifyPrimaryInstance();
            return false;
        }

        _cancellation = new CancellationTokenSource();
        _ = ListenForActivationAsync(dispatcher, _cancellation.Token);
        return true;
    }

    public void Dispose()
    {
        _cancellation?.Cancel();
        _mutex?.Dispose();
        _cancellation?.Dispose();
        _cancellation = null;
        _mutex = null;
    }

    private async Task ListenForActivationAsync(Dispatcher dispatcher, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                var buffer = new byte[1];
                await server.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);

                _ = dispatcher.BeginInvoke(
                    DispatcherPriority.Normal,
                    new Action(() => ActivationRequested?.Invoke(this, EventArgs.Empty)));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (IOException)
            {
                // A second launch may disappear while the pipe is connecting.
            }
            catch (UnauthorizedAccessException)
            {
                // A stale pipe registration must not leave the application
                // without a visible primary window.
                return;
            }
        }
    }

    private static void NotifyPrimaryInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(750);
            client.WriteByte(1);
            client.Flush();
        }
        catch (IOException)
        {
            // The primary instance may be between startup and pipe creation.
        }
        catch (TimeoutException)
        {
            // The current process still exits; no background mode is created.
        }
        catch (UnauthorizedAccessException)
        {
            // A stale pipe owned by another user cannot be used for activation.
        }
    }
}
