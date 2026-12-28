#if WINDOWS
using Microsoft.Win32;
#endif
using System.Diagnostics;

namespace LockScreen.App;

/// <summary>Observe les transitions de session sans lire les identifiants système.</summary>
internal sealed class SessionUnlockMonitor : IDisposable
{
    private const int MaximumProtocolLineLength = 64;
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(5);
    private const string MacListenerScript = """
        ObjC.import('Foundation');
        ObjC.import('CoreGraphics');
        ObjC.bindFunction('CGSessionCopyCurrentDictionary', ['id', []]);

        function writeProtocolMessage(message) {
          var text = $.NSString.alloc.initWithUTF8String(message + '\n');
          var data = text.dataUsingEncoding($.NSUTF8StringEncoding);
          $.NSFileHandle.fileHandleWithStandardOutput.writeData(data);
        }

        var center = $.NSDistributedNotificationCenter.defaultCenter;
        var lockedToken = center.addObserverForNameObjectQueueUsingBlock(
          $('com.apple.screenIsLocked'), $(), $(),
          function (_) { writeProtocolMessage('LOCKED'); }
        );
        var unlockedToken = center.addObserverForNameObjectQueueUsingBlock(
          $('com.apple.screenIsUnlocked'), $(), $(),
          function (_) { writeProtocolMessage('UNLOCKED'); }
        );

        var session = ObjC.deepUnwrap($.CGSessionCopyCurrentDictionary());
        var initialState = 'UNKNOWN';
        if (session && session['CGSSessionScreenIsLocked'] === true) {
          initialState = 'LOCKED';
        } else if (session &&
                   session['kCGSSessionOnConsoleKey'] === true &&
                   session['kCGSessionLoginDoneKey'] === true) {
          initialState = 'UNLOCKED';
        }
        writeProtocolMessage(initialState);
        writeProtocolMessage('READY');
        $.NSRunLoop.currentRunLoop.run;
        """;

    private readonly TaskCompletionSource<bool> _ready =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Process? _macListener;
    private int _started;
    private int _disposed;
    private int _unavailableRaised;
    private bool _initialStateReceived;
    private bool _initialStateUnknown;
    private volatile bool _macReady;
#if WINDOWS
    private bool _windowsSubscribed;
#endif

    public event Action? SessionLocked;

    public event Action? SessionUnlocked;

    public event Action? ListenerUnavailable;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (Interlocked.Exchange(ref _started, 1) != 0)
        {
            return;
        }

#if WINDOWS
        if (OperatingSystem.IsWindows())
        {
            SystemEvents.SessionSwitch += OnSessionSwitch;
            _windowsSubscribed = true;
            return;
        }
#endif

        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        try
        {
            StartMacListener();
            await _ready.Task.WaitAsync(StartupTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            StopMacListener();
            throw;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

#if WINDOWS
        if (_windowsSubscribed)
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            _windowsSubscribed = false;
        }
#endif

        StopMacListener();
    }

    private void StartMacListener()
    {
        var startInfo = new ProcessStartInfo("/usr/bin/osascript")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("-l");
        startInfo.ArgumentList.Add("JavaScript");
        startInfo.ArgumentList.Add("-e");
        startInfo.ArgumentList.Add(MacListenerScript);

        var process = new Process
        {
            StartInfo = startInfo,
            EnableRaisingEvents = true,
        };
        process.OutputDataReceived += OnMacOutput;
        process.ErrorDataReceived += OnMacError;
        process.Exited += OnMacExited;
        _macListener = process;

        if (!process.Start())
        {
            throw new InvalidOperationException("Le listener macOS n’a pas démarré.");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    private void OnMacOutput(object sender, DataReceivedEventArgs e)
    {
        string? line = e.Data;
        if (Volatile.Read(ref _disposed) != 0 || line is null || line.Length > MaximumProtocolLineLength)
        {
            return;
        }

        if (!_ready.Task.IsCompleted)
        {
            if (!_initialStateReceived)
            {
                _initialStateReceived = true;
                switch (line)
                {
                    case "LOCKED":
                        SessionLocked?.Invoke();
                        break;
                    case "UNLOCKED":
                        break;
                    case "UNKNOWN":
                        _initialStateUnknown = true;
                        break;
                    default:
                        _initialStateUnknown = true;
                        break;
                }

                return;
            }

            if (line == "READY")
            {
                if (_initialStateUnknown)
                {
                    _ready.TrySetException(new InvalidOperationException(
                        "L’état initial de la session macOS est inconnu."));
                }
                else
                {
                    _macReady = true;
                    _ready.TrySetResult(true);
                }

                return;
            }

            if (line is "LOCKED" or "UNLOCKED")
            {
                if (line == "LOCKED")
                {
                    SessionLocked?.Invoke();
                }
                else
                {
                    SessionUnlocked?.Invoke();
                }

                return;
            }

            _initialStateUnknown = true;
            return;
        }

        if (line == "LOCKED")
        {
            SessionLocked?.Invoke();
        }
        else if (line == "UNLOCKED")
        {
            SessionUnlocked?.Invoke();
        }
    }

    private static void OnMacError(object sender, DataReceivedEventArgs e)
    {
        // Le flux est drainé pour éviter de bloquer osascript ; son contenu n’est jamais journalisé.
    }

    private void OnMacExited(object? sender, EventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (!_macReady)
        {
            _ready.TrySetException(new InvalidOperationException(
                "Le listener macOS s’est arrêté avant READY."));
            return;
        }

        if (Interlocked.Exchange(ref _unavailableRaised, 1) == 0)
        {
            ListenerUnavailable?.Invoke();
        }
    }

    private void StopMacListener()
    {
        Process? process = Interlocked.Exchange(ref _macListener, null);
        if (process is null)
        {
            return;
        }

        process.OutputDataReceived -= OnMacOutput;
        process.ErrorDataReceived -= OnMacError;
        process.Exited -= OnMacExited;

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                _ = process.WaitForExit(milliseconds: 1500);
            }
        }
        catch (InvalidOperationException)
        {
            // Le processus peut s’être arrêté entre le contrôle et Kill.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // L’arrêt du processus ne doit pas empêcher la fermeture de LockScreen.
        }
        finally
        {
            process.Dispose();
        }
    }

#if WINDOWS
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            SessionLocked?.Invoke();
        }
        else if (e.Reason == SessionSwitchReason.SessionUnlock)
        {
            SessionUnlocked?.Invoke();
        }
    }
#endif
}
