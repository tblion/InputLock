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
    private readonly SessionUnlockMonitor _sessionUnlockMonitor = new();
    private readonly SemaphoreSlim _sessionSwitchGate = new(1, 1);
    private readonly TaskCompletionSource<bool> _sessionMonitorReady =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly INotificationService _notifications;
    private readonly SystemPhotoStorage _storage;
    private readonly ShortcutMatcher _shortcut = new();
    private readonly PhotoSessionCounter _photoCounter = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly LockScreenOverlayService _overlayService = new();

    private ICamera _camera;
    private int _cameraIndex;
    private TrayIconService? _tray;
    private int _disposed;
    private long _overlayVersion;
    private volatile bool _hookRunning;
    private volatile bool _matcherPaused;
    private bool _systemSessionLocked;
    private bool _sessionMonitorFailed;
    private Action<InputEvent>? _captureSink; // sous _gate ; null = routage normal

    /// <summary>Ouverture des réglages (App câble SettingsWindow — Task 11).</summary>
    public event Action? SettingsRequested;

    /// <summary>Premier lancement non configuré (App câble AssistantWindow — Task 11).</summary>
    public event Action? AssistantRequested;

    /// <summary>Permissions système (assistant : Check + OpenSystemSettings).</summary>
    public IPermissionService Permissions => _permissions;

    /// <summary>État d'une autorisation précise, sans ouvrir de demande système.</summary>
    public PermissionStatus CheckPermission(PermissionKind kind) => _permissions.Check(kind);

    /// <summary>Caméra courante (assistant : aperçu ; remplacée par ApplySettings).</summary>
    public ICamera Camera => _camera;

    /// <summary>Réglages persistés actuellement (fusion sûre : ne jamais réutiliser un snapshot périmé).</summary>
    public Settings CurrentSettings => _settingsStore.Load();

    /// <summary>Le hook global écoute (capture clavier possible).</summary>
    public bool IsHookRunning => _hookRunning;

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
        _tray.AssistantRequested += () => AssistantRequested?.Invoke();
        _tray.SettingsRequested += () => SettingsRequested?.Invoke();
        _tray.QuitRequested += Shutdown;

        _blocker.Input += OnBlockerInput;
        _machine.StateChanged += OnStateChanged;
        _machine.PhotoRequested += OnPhotoRequested;
        _machine.BlockRequested += OnBlockRequested;
        _machine.UnblockRequested += OnUnblockRequested;
        _machine.UnblockedWithReason += OnUnblockedWithReason;
        _sessionUnlockMonitor.SessionLocked += OnSystemSessionLocked;
        _sessionUnlockMonitor.SessionUnlocked += OnSystemSessionUnlocked;
        _sessionUnlockMonitor.ListenerUnavailable += OnSessionUnlockMonitorUnavailable;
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
            _ = StartPlatformListenersAsync();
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

        QueueOverlayReconciliation(settings: settings);
    }

    /// <summary>
    /// Fin de l'assistant (F1–F5) : enregistre combinaison + code (PBKDF2), marque Configured,
    /// bascule la machine NotConfigured ⇒ Free et met à jour le tray. À appeler depuis le thread UI.
    /// </summary>
    public void CompleteAssistantConfiguration(IReadOnlyList<KeyId> combination, IReadOnlyList<KeyId> code)
    {
        lock (_gate)
        {
            _secrets.SetCombination(combination);
            _secrets.SetCode(code);
            var settings = _settingsStore.Load();
            _settingsStore.Save(settings with
            {
                Configured = true,
                Combination = combination,
                CodeHashBase64 = _secrets.CodeHashBase64,
                CodeSaltBase64 = _secrets.CodeSaltBase64,
            });
            _machine.MarkConfigured();
        }

        Dispatcher.UIThread.Post(UpdateTray);
    }

    /// <summary>Vérifie un code saisi (réglages : ancien code requis pour changer le code).</summary>
    public bool VerifyCode(IReadOnlyList<KeyId> code) => _secrets.VerifyCode(code);

    /// <summary>
    /// Sauvegarde les réglages édités par la fenêtre SettingsWindow. Fusion avec un snapshot FRAIS
    /// du store : les champs sécrets (hash/salt/combinaison) et Configured ne sont jamais écrasés
    /// par un snapshot périmé portés par la fenêtre. Les changements de code/combinaison passent
    /// par <see cref="ChangeCode"/> / <see cref="ChangeCombination"/>.
    /// </summary>
    public void SaveSettings(Settings edited)
    {
        var fresh = _settingsStore.Load();
        _settingsStore.Save(edited with
        {
            Configured = fresh.Configured,
            CodeHashBase64 = fresh.CodeHashBase64,
            CodeSaltBase64 = fresh.CodeSaltBase64,
            Combination = fresh.Combination,
        });
        ApplySettings();
    }

    /// <summary>Change le code de déverrouillage (PBKDF2 re-dérivé) et persiste le nouveau hash/salt.</summary>
    public void ChangeCode(IReadOnlyList<KeyId> code)
    {
        lock (_gate)
        {
            _secrets.SetCode(code);
            var settings = _settingsStore.Load();
            _settingsStore.Save(settings with
            {
                CodeHashBase64 = _secrets.CodeHashBase64,
                CodeSaltBase64 = _secrets.CodeSaltBase64,
            });
        }
    }

    /// <summary>Change la combinaison de déverrouillage (clair, spec) et persiste.</summary>
    public void ChangeCombination(IReadOnlyList<KeyId> combination)
    {
        lock (_gate)
        {
            _secrets.SetCombination(combination);
            var settings = _settingsStore.Load();
            _settingsStore.Save(settings with { Combination = combination });
        }
    }

    /// <summary>
    /// Relance l'écoute du hook après obtention des permissions (assistant). Sans effet si le hook
    /// tourne déjà (alors succès immédiat). Retourne true si le hook écoute après la tentative ;
    /// le tray est mis à jour (succès ⇒ état restauré, échec ⇒ message plateau).
    /// </summary>
    public async Task<bool> RestartListeningAsync()
    {
        bool monitorReady;
        try
        {
            monitorReady = await _sessionMonitorReady.Task.WaitAsync(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        if (!monitorReady)
        {
            return false;
        }

        try
        {
            await _sessionSwitchGate.WaitAsync(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        try
        {
            lock (_gate)
            {
                if (_systemSessionLocked)
                {
                    return false;
                }
            }

            return await TryStartListeningAsync();
        }
        finally
        {
            _sessionSwitchGate.Release();
        }
    }

    private async Task StartPlatformListenersAsync()
    {
        try
        {
            await _sessionUnlockMonitor.StartAsync(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception)
        {
            _sessionMonitorReady.TrySetResult(false);
            OnSessionUnlockMonitorUnavailable();
            return;
        }

        _sessionMonitorReady.TrySetResult(true);
        try
        {
            await _sessionSwitchGate.WaitAsync(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            bool sessionLocked;
            lock (_gate)
            {
                sessionLocked = _systemSessionLocked;
            }

            if (!sessionLocked)
            {
                _ = await TryStartListeningAsync();
            }
        }
        finally
        {
            _sessionSwitchGate.Release();
        }
    }

    private async Task<bool> TryStartListeningAsync()
    {
        if (_cts.IsCancellationRequested)
        {
            return false;
        }

        try
        {
            await _blocker.StartListeningAsync(_cts.Token);
            _hookRunning = true;
            Dispatcher.UIThread.Post(() =>
            {
                _tray?.ClearPlatformMessage();
                UpdateTray();
            });
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _tray?.SetPlatformMessage("Blocage indisponible : " + ex.GetType().Name));
            return false;
        }
    }

    /// <summary>
    /// Dirige tout événement hook vers <paramref name="sink"/> (assistant/réglages : capture de
    /// combinaison ou de code) au lieu du routage machine/matcheur. <c>null</c> rétablit le
    /// routage normal. À appeler depuis le thread UI ; le sink lui-même est invoqué depuis le
    /// thread consommateur du hook et doit être rapide (pas d'E/S).
    /// </summary>
    public void SetCaptureSink(Action<InputEvent>? sink)
    {
        lock (_gate)
        {
            _captureSink = sink;
        }
    }

    /// <summary>Suspend le matcheur de raccourci global (réglages ouvertes : frapper le raccourci
    /// courant ne doit pas déclencher un verrouillage). Idempotent.</summary>
    public void PauseShortcutMatcher() => _matcherPaused = true;

    /// <summary>Résume le matcheur suspendu. Idempotent.</summary>
    public void ResumeShortcutMatcher() => _matcherPaused = false;

    private void OnBlockerInput(InputEvent e)
    {
        lock (_gate)
        {
            if (_systemSessionLocked)
            {
                return;
            }

            // Filet de sécurité : si la machine est en cours de verrouillage ou bloquée, les
            // événements retournent toujours à la machine (déverrouillage possible même avec
            // une fenêtre d'assistant/réglages ouverte). Le sink ne prime que hors verrouillage.
            if (_captureSink is { } sink && _machine.State is LockState.NotConfigured or LockState.Free)
            {
                sink(e); // capture assistant/réglages : le routage normal est suspendu
                return;
            }

            if (_machine.State == LockState.Free)
            {
                if (_matcherPaused)
                {
                    return; // réglages ouvertes : ignorer les frappées (pas de verrouillage parasite)
                }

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
        QueueOverlayReconciliation(state: state);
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

    private void OnSystemSessionUnlocked()
    {
        _ = ResumeAfterSystemSessionUnlockAsync();
    }

    private void OnSystemSessionLocked()
    {
        lock (_gate)
        {
            if (_systemSessionLocked || Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            _systemSessionLocked = true;
            if (_machine.State is LockState.Blocked or LockState.AwaitRelease)
            {
                OnUnblockRequested();
            }
            else if (_machine.State == LockState.Countdown)
            {
                _machine.CancelCountdown();
            }
        }

        _ = StopForSystemSessionLockAsync();
    }

    private async Task StopForSystemSessionLockAsync()
    {
        try
        {
            await _sessionSwitchGate.WaitAsync(_cts.Token);
            try
            {
                if (Volatile.Read(ref _disposed) == 0)
                {
                    await _blocker.StopListeningAsync();
                    _hookRunning = false;
                }
            }
            finally
            {
                _sessionSwitchGate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // La fermeture de l’application annule la transition en cours.
        }
        catch (Exception)
        {
            OnSessionUnlockMonitorUnavailable();
        }
    }

    private async Task ResumeAfterSystemSessionUnlockAsync()
    {
        try
        {
            await _sessionSwitchGate.WaitAsync(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            lock (_gate)
            {
                if (!_systemSessionLocked || Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }
            }

            bool listening = await TryStartListeningAsync();
            lock (_gate)
            {
                _systemSessionLocked = false;
                _machine.OnSystemSessionUnlocked();
            }

            if (!listening)
            {
                Dispatcher.UIThread.Post(() =>
                    _tray?.SetPlatformMessage("Écoute clavier indisponible après le retour de session"));
            }
        }
        finally
        {
            _sessionSwitchGate.Release();
        }
    }

    private void OnSessionUnlockMonitorUnavailable()
    {
        lock (_gate)
        {
            if (_sessionMonitorFailed || Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            _sessionMonitorFailed = true;
            _systemSessionLocked = true;
        }

        _sessionMonitorReady.TrySetResult(false);
        _ = ApplySessionMonitorFallbackAsync();
    }

    private async Task ApplySessionMonitorFallbackAsync()
    {
        try
        {
            await _sessionSwitchGate.WaitAsync(_cts.Token);
            try
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }

                await _blocker.StopListeningAsync();
                _hookRunning = false;
                lock (_gate)
                {
                    if (_machine.State == LockState.Countdown)
                    {
                        _machine.CancelCountdown();
                    }

                    if (_machine.State is LockState.Blocked or LockState.AwaitRelease)
                    {
                        _machine.OnSystemSessionUnlocked();
                    }
                }

                Dispatcher.UIThread.Post(() =>
                    _tray?.SetPlatformMessage("Détection du retour de session indisponible — relancez LockScreen"));
            }
            finally
            {
                _sessionSwitchGate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // La fermeture de l’application annule le repli.
        }
        catch (Exception)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            _blocker.Unblock();
            lock (_gate)
            {
                if (_machine.State == LockState.Countdown)
                {
                    _machine.CancelCountdown();
                }

                if (_machine.State is LockState.Blocked or LockState.AwaitRelease)
                {
                    _machine.OnSystemSessionUnlocked();
                }
            }

            Dispatcher.UIThread.Post(() =>
                _tray?.SetPlatformMessage("Écoute clavier indisponible — relancez LockScreen"));
        }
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

        QueueOverlayClose();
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

    private void QueueOverlayReconciliation(LockState? state = null, Settings? settings = null)
    {
        long version;
        LockState snapshotState;
        Settings snapshotSettings;
        lock (_gate)
        {
            version = ++_overlayVersion;
            snapshotState = state ?? _machine.State;
            snapshotSettings = settings ?? _settingsStore.Load();
        }

        try
        {
            Dispatcher.UIThread.Post(() => _overlayService.Update(version, snapshotState, snapshotSettings));
        }
        catch (Exception)
        {
            // Le Dispatcher peut déjà être arrêté pendant une fermeture d’urgence.
        }
    }

    private void QueueOverlayClose()
    {
        long version;
        lock (_gate)
        {
            version = ++_overlayVersion;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            _overlayService.CloseAll(version);
            return;
        }

        try
        {
            Dispatcher.UIThread.Post(() => _overlayService.CloseAll(version));
        }
        catch (Exception)
        {
            // La libération du hook reste prioritaire si le Dispatcher n’accepte plus de tâches.
        }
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
        _sessionMonitorReady.TrySetResult(false);
        _sessionUnlockMonitor.SessionLocked -= OnSystemSessionLocked;
        _sessionUnlockMonitor.SessionUnlocked -= OnSystemSessionUnlocked;
        _sessionUnlockMonitor.ListenerUnavailable -= OnSessionUnlockMonitorUnavailable;
        _sessionUnlockMonitor.Dispose();
        long overlayVersion;
        lock (_gate)
        {
            overlayVersion = ++_overlayVersion;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            _overlayService.CloseAll(overlayVersion);
        }
        else
        {
            try
            {
                Dispatcher.UIThread.Post(() => _overlayService.CloseAll(overlayVersion));
            }
            catch (Exception)
            {
                // À la fermeture du Dispatcher, l’OS détruira les fenêtres avec le processus.
            }
        }

        _blocker.Dispose(); // débloque + arrête le hook + complète le Channel
    }
}
