using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using LockScreen.Core;
using LockScreen.Platform;
using LockScreen.Platform.Notifications;
using System.Runtime.InteropServices;

namespace LockScreen.App;

/// <summary>
/// Composition root + câblage complet (plan Task 10). Chaque événement a un propriétaire unique :
/// - ShortcutMatcher ← blocker.Input pendant Free ⇒ Hit ⇒ StartCountdown (F6) ;
/// - machine.OnInput ← blocker.Input pendant Countdown/AwaitRelease/Blocked ;
/// - PhotoRequested ⇒ capture hors thread du handler + Write + compteur (pas de toast par photo :
///   la spec fixe seulement le toast de verrouillage F7 et le toast « N photos » F19) ;
/// - StateChanged ⇒ libellé/tooltip tray + toast « Verrouillage dans 3 s » ;
/// - BlockRequested ⇒ blocker.Block() (exception ⇒ ForceUnblock, filet j) ;
/// - UnblockRequested ⇒ blocker.Unblock() dans try/catch ;
/// - UnblockedWithReason ⇒ toast « Déverrouillé (N photos) » + remise à zéro du compteur ;
/// - ProcessExit/UnhandledException ⇒ libération d'urgence (filet j).
/// La machine n'est pas thread-safe : tous les appels passent sous <see cref="_gate"/>.
/// </summary>
public sealed class AppServices : IDisposable
{
    private readonly object _gate = new();
    private readonly TimeProvider _time = TimeProvider.System;
    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LockScreen",
        "settings.json");

    private readonly SettingsStore _settingsStore;
    private readonly SecretStore _secrets = new();
    private readonly PhotoPolicy _policy;
    private readonly PermissionService _permissions = new();
    private readonly LockStateMachine _machine;
    private readonly IInputBlocker _blocker;
    private readonly INotificationService _notifications;
    private readonly SystemPhotoStorage _storage;
    private readonly ShortcutMatcher _shortcut = new();
    private readonly PhotoSessionCounter _photoCounter = new();
    private readonly CancellationTokenSource _cts = new();

    private ICamera _camera;
    private int _cameraIndex;
    private TrayIconService? _tray;
    private int _disposed;

    /// <summary>Ouverture des réglages (App câble SettingsWindow — Task 11).</summary>
    public event Action? SettingsRequested;

    /// <summary>Premier lancement non configuré (App câble AssistantWindow — Task 11).</summary>
    public event Action? AssistantRequested;

    public AppServices()
    {
        _settingsStore = new SettingsStore(_settingsPath);
        var settings = _settingsStore.Load();
        _secrets.Restore(settings.CodeHashBase64, settings.CodeSaltBase64, settings.Combination);
        _policy = new PhotoPolicy(_time);
        _machine = new LockStateMachine(_time, _settingsStore, _secrets, _policy, _permissions);
        _blocker = new SharpHookInputBlocker();
        _cameraIndex = settings.CameraIndex;
        _camera = new OpenCvSharpCamera(_cameraIndex);
        _notifications = NotificationFactory.Create();
        _storage = new SystemPhotoStorage(_policy);
        _shortcut.SetExpected(settings.LockShortcut);
    }

    public void Initialize(TrayIconService tray)
    {
        _tray = tray;
        _tray.LockRequested += () => RunOnMachine(() => _machine.StartCountdown());
        _tray.CancelRequested += () => RunOnMachine(() => _machine.CancelCountdown());
        _tray.SettingsRequested += () => SettingsRequested?.Invoke();
        _tray.QuitRequested += Shutdown;

        _blocker.Input += OnBlockerInput;
        _machine.StateChanged += OnStateChanged;
        _machine.PhotoRequested += OnPhotoRequested;
        _machine.BlockRequested += OnBlockRequested;
        _machine.UnblockRequested += OnUnblockRequested;
        _machine.UnblockedWithReason += OnUnblockedWithReason;
        _shortcut.Hit += OnShortcutHit;

        // Filets de sécurité (plan j) : toute sortie libère les entrées
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            EmergencyRelease(e.ExceptionObject?.GetType().Name ?? "Unknown");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => EmergencyRelease("ProcessExit");

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            // Linux = phase 4 (aucun runtime OpenCV/hook validé ici) : message plateau
            tray.SetPlatformMessage("blocage indisponible ici");
        }
        else
        {
            _ = StartListeningAsync();
        }

        UpdateTray();

        if (!_settingsStore.Load().Configured)
        {
            AssistantRequested?.Invoke();
        }
    }

    /// <summary>Recharge réglages + secrets + raccourci ; reconstruit la caméra si index changé.</summary>
    public void ApplySettings()
    {
        var settings = _settingsStore.Load();
        lock (_gate)
        {
            _secrets.Restore(settings.CodeHashBase64, settings.CodeSaltBase64, settings.Combination);
            _shortcut.SetExpected(settings.LockShortcut);
        }

        if (settings.CameraIndex != _cameraIndex)
        {
            _cameraIndex = settings.CameraIndex;
            _camera = new OpenCvSharpCamera(_cameraIndex);
        }
    }

    private async Task StartListeningAsync()
    {
        try
        {
            await _blocker.StartListeningAsync(_cts.Token);
        }
        catch (Exception ex)
        {
            // permissions manquantes ou hook impossible : message plateau, jamais fatal
            Dispatcher.UIThread.Post(() =>
                _tray?.SetPlatformMessage("Blocage indisponible : " + ex.GetType().Name));
        }
    }

    private void OnBlockerInput(InputEvent e)
    {
        lock (_gate)
        {
            if (_machine.State == LockState.Free)
            {
                // raccourci global (F6) : matcheur alimenté seulement pendant Free
                if (e.Kind == InputKind.KeyPressed && e.Key is { } pressed)
                {
                    _shortcut.OnKeyPressed(pressed);
                }
                else if (e.Kind == InputKind.KeyReleased && e.Key is { } released)
                {
                    _shortcut.OnKeyReleased(released);
                }
            }
            else
            {
                _machine.OnInput(e);
            }
        }
    }

    private void OnShortcutHit()
    {
        // déjà sous _gate via OnBlockerInput (verrou ré-entrant) ; la machine garde l'état Free
        _machine.StartCountdown();
    }

    private void OnStateChanged(LockState state)
    {
        Dispatcher.UIThread.Post(UpdateTray);
        if (state == LockState.Countdown)
        {
            Notify("LockScreen", "Verrouillage dans 3 s…"); // F7
        }
    }

    private void OnPhotoRequested(PhotoReason reason)
    {
        // aucune E/S synchrone ici : capture déportée (spec : handler sans I/O)
        var when = _time.GetUtcNow();
        _ = CaptureAndStoreAsync(when);
    }

    private async Task CaptureAndStoreAsync(DateTimeOffset when)
    {
        try
        {
            byte[]? jpeg = await _camera.CaptureJpegAsync(_cts.Token);
            if (jpeg is null)
            {
                return;
            }

            _storage.Write(jpeg, when);
            _photoCounter.Increment();
        }
        catch (Exception)
        {
            // photo ratée : jamais fatal (spécification)
        }
    }

    private void OnBlockRequested()
    {
        try
        {
            _blocker.Block();
        }
        catch (Exception ex)
        {
            // filet (plan j) : exception de blocage ⇒ libération immédiate.
            // ForceUnblock préfixe déjà « Error: » — on passe la raison brute.
            RunOnMachine(() => _machine.ForceUnblock(ex.GetType().Name));
        }
    }

    private void OnUnblockRequested()
    {
        try
        {
            _blocker.Unblock();
        }
        catch (Exception)
        {
            // Unblock est idempotent et ne lance jamais par contrat
        }
    }

    private void OnUnblockedWithReason(string reason)
    {
        int photos = _photoCounter.Count;
        _photoCounter.Reset();
        Notify("LockScreen", $"Déverrouillé ({PhotosLabel(photos)})"); // F19
    }

    private void EmergencyRelease(string source)
    {
        try
        {
            _blocker.Unblock();
        }
        catch (Exception)
        {
        }

        try
        {
            RunOnMachine(() => _machine.ForceUnblock(source));
        }
        catch (Exception)
        {
        }
    }

    private void RunOnMachine(Action action)
    {
        lock (_gate)
        {
            action();
        }
    }

    private void UpdateTray()
    {
        _tray?.SetState(_machine.State);
    }

    private void Notify(string title, string body)
    {
        try
        {
            _ = _notifications.ShowAsync(title, body);
        }
        catch (Exception)
        {
            // un toast raté ne doit jamais faire tomber l'application
        }
    }

    private static string PhotosLabel(int count) => count <= 1 ? $"{count} photo" : $"{count} photos";

    private void Shutdown()
    {
        Dispose();
        // Avalonia 12 : le shutdown appartient au lifetime (Application.Shutdown n'existe pas)
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            lifetime.Shutdown();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _cts.Cancel();
        _blocker.Dispose(); // débloque + arrête le hook + complète le Channel
    }
}