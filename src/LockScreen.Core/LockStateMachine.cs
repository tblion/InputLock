namespace LockScreen.Core;

/// <summary>
/// Machine à états complète du verrouillage (spec F7–F17). Zéro dépendance OS :
/// l'App câble <see cref="BlockRequested"/>/<see cref="UnblockRequested"/> vers
/// <see cref="IInputBlocker"/> et <see cref="PhotoRequested"/> vers le pipeline photo.
/// </summary>
public sealed class LockStateMachine
{
    private static readonly TimeSpan CountdownDuration = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan FirstPressDelay = TimeSpan.FromSeconds(3); // F17

    private readonly TimeProvider _time;
    private readonly SettingsStore _store;
    private readonly SecretStore _secrets;
    private readonly PhotoPolicy _policy;
    private readonly IPermissionService _permissions;

    private readonly HashSet<KeyId> _heldKeys = [];
    private readonly UnlockMatcher _unlock;
    private readonly CombinationMatcher _combination = new();

    private ITimer? _countdownTimer;
    private ITimer? _firstPressTimer;
    private ITimer? _maxDurationTimer;

    private LockState _state;

    public LockStateMachine(TimeProvider time, SettingsStore store, SecretStore secrets,
                            PhotoPolicy policy, IPermissionService permissions)
    {
        _time = time;
        _store = store;
        _secrets = secrets;
        _policy = policy;
        _permissions = permissions;

        _unlock = new UnlockMatcher(time);
        _unlock.Submitted += OnSubmitted;
        _unlock.EscapeMidEntry += () => RequestPhoto(PhotoReason.EscapeMidEntry);
        _unlock.AbandonElapsed += () => RequestPhoto(PhotoReason.AbandonFiveSeconds);
        _combination.Matched += OnCombinationMatched;

        _state = store.Load().Configured ? LockState.Free : LockState.NotConfigured;
    }

    public LockState State => _state;

    public event Action<LockState>? StateChanged;

    /// <summary>Cadence F16 appliquée ici : seule une capture audible émet l'événement.</summary>
    public event Action<PhotoReason>? PhotoRequested;

    /// <summary>App ⇒ IInputBlocker.Block().</summary>
    public event Action? BlockRequested;

    /// <summary>App ⇒ IInputBlocker.Unblock().</summary>
    public event Action? UnblockRequested;

    /// <summary>« Manual », « AutoUnlock », « Error:&lt;raison&gt; ».</summary>
    public event Action<string>? UnblockedWithReason;

    /// <summary>Free seulement ; refusé si non configuré ou countdown déjà en cours (Focus 6).</summary>
    public void StartCountdown()
    {
        if (_state != LockState.Free || !_store.Load().Configured)
        {
            return;
        }

        _heldKeys.Clear();
        _countdownTimer = _time.CreateTimer(OnCountdownTick, null, CountdownDuration, Timeout.InfiniteTimeSpan);
        SetState(LockState.Countdown);
    }

    /// <summary>Countdown → Free (F7 : annulable).</summary>
    public void CancelCountdown()
    {
        if (_state != LockState.Countdown)
        {
            return;
        }

        _countdownTimer?.Dispose();
        _countdownTimer = null;
        SetState(LockState.Free);
    }

    /// <summary>
    /// NotConfigured → Free quand l'assistant vient de terminer la configuration (F1–F5).
    /// Le store doit dire Configured (l'assistant enregistre avant d'appeler) ; no-op sinon
    /// et dans tout autre état : la machine ne régresse jamais.
    /// </summary>
    public void MarkConfigured()
    {
        if (_state != LockState.NotConfigured || !_store.Load().Configured)
        {
            return;
        }

        SetState(LockState.Free);
    }

    /// <summary>
    /// Entrée brute du hook. KeyPressed/Released : suivi des touches tenues + matcheurs
    /// (uniquement pendant <see cref="LockState.Blocked"/>). MousePressed : FirstPress aussi
    /// (F14 « touche ou clic » ; le simple déplacement ne compte pas).
    /// </summary>
    public void OnInput(InputEvent e)
    {
        switch (e.Kind)
        {
            case InputKind.KeyPressed:
                if (e.Key is { } key)
                {
                    _heldKeys.Add(key);
                    if (_state == LockState.Blocked)
                    {
                        ArmFirstPress();
                        if (key.Value == KeyIdMap.Enter)
                        {
                            _unlock.Submit();
                        }
                        else
                        {
                            _unlock.Feed(key); // route Échap, filtre la ligne principale
                            _combination.OnKeyPressed(key);
                        }
                    }
                }

                break;

            case InputKind.KeyReleased:
                if (e.Key is { } releasedKey)
                {
                    _heldKeys.Remove(releasedKey);
                    if (_state == LockState.Blocked)
                    {
                        _combination.OnKeyReleased(releasedKey);
                    }
                    else if (_state == LockState.AwaitRelease && _heldKeys.Count == 0)
                    {
                        EnterBlocked(); // F8 : blocage seulement quand TOUTES les touches sont relâchées
                    }
                }

                break;

            case InputKind.MousePressed:
                if (_state == LockState.Blocked)
                {
                    ArmFirstPress();
                }

                break;
        }
    }

    /// <summary>Depuis n'importe quel état verrouillé ⇒ Free + UnblockRequested (plan Task 7).</summary>
    public void ForceUnblock(string reason)
    {
        if (_state == LockState.NotConfigured)
        {
            return; // rien à débloquer si jamais configuré
        }

        LeaveBlocked($"Error:{reason}");
    }

    private void OnCountdownTick(object? state)
    {
        if (_state != LockState.Countdown)
        {
            return;
        }

        _countdownTimer?.Dispose();
        _countdownTimer = null;
        SetState(LockState.AwaitRelease);
        if (_heldKeys.Count == 0)
        {
            EnterBlocked();
        }
    }

    private void EnterBlocked()
    {
        // Focus 5 : Check() AVANT BlockRequested — permission refusée ⇒ jamais de blocage
        if (_permissions.Check() == PermissionStatus.Denied)
        {
            ForceUnblock("PermissionsDenied");
            return;
        }

        // synchronise la combinaison attendue (changements à chaud via les réglages)
        _combination.SetExpected(_secrets.Combination);

        BlockRequested?.Invoke();
        SetState(LockState.Blocked);

        var minutes = _store.Load().MaxDurationMinutes; // F13 : auto-unlock 1–480 min
        _maxDurationTimer = _time.CreateTimer(
            OnAutoUnlockTick, null, TimeSpan.FromMinutes(minutes), Timeout.InfiniteTimeSpan);
    }

    private void OnAutoUnlockTick(object? state)
    {
        if (_state == LockState.Blocked)
        {
            LeaveBlocked("AutoUnlock");
        }
    }

    private void OnSubmitted(IReadOnlyList<KeyId> buffer)
    {
        if (_state != LockState.Blocked)
        {
            return;
        }

        if (_secrets.VerifyCode(buffer))
        {
            LeaveBlocked("Manual"); // F17 : le succès annule la capture FirstPress différée
        }
        else
        {
            RequestPhoto(PhotoReason.WrongCodeEnter); // F15 : reste bloqué
        }
    }

    private void OnCombinationMatched()
    {
        if (_state == LockState.Blocked)
        {
            LeaveBlocked("Manual"); // déverrouillage par combinaison, sans Entrée (F11)
        }
    }

    private void ArmFirstPress()
    {
        // Différé 3 s relancé à chaque appui pendant Blocked (F14/F17)
        if (_firstPressTimer is null)
        {
            _firstPressTimer = _time.CreateTimer(OnFirstPressTick, null, FirstPressDelay, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _firstPressTimer.Change(FirstPressDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void OnFirstPressTick(object? state)
    {
        _firstPressTimer = null; // timer unique consommé : le prochain appui en recrée un
        if (_state == LockState.Blocked)
        {
            RequestPhoto(PhotoReason.FirstPress);
        }
    }

    private void RequestPhoto(PhotoReason reason)
    {
        var now = _time.GetUtcNow();
        if (!_store.Load().PhotosEnabled || !_policy.CanCapture(now))
        {
            return;
        }

        _policy.RecordCapture(now);
        PhotoRequested?.Invoke(reason);
    }

    private void LeaveBlocked(string reason)
    {
        _countdownTimer?.Dispose();
        _countdownTimer = null;
        _firstPressTimer?.Dispose(); // F17 : annulation de la capture différée
        _firstPressTimer = null;
        _maxDurationTimer?.Dispose();
        _maxDurationTimer = null;
        _unlock.Reset(); // vide le buffer et tue le timer d'abandon
        _combination.Reset();
        _heldKeys.Clear();

        UnblockRequested?.Invoke();
        UnblockedWithReason?.Invoke(reason);
        SetState(LockState.Free);
    }

    private void SetState(LockState next)
    {
        if (_state == next)
        {
            return;
        }

        _state = next;
        StateChanged?.Invoke(next);
    }
}