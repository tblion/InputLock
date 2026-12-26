using LockScreen.Core;
using LockScreen.Core.Tests.Fakes;

namespace LockScreen.Core.Tests;

public class LockStateMachineTests : IDisposable
{
    private readonly string _settingsPath = Path.Combine(Path.GetTempPath(), $"lockscreen-machine-{Guid.NewGuid():N}.json");
    private readonly FakeTimeProvider _time = new();
    private readonly FakePermissionService _permissions = new();
    private readonly List<PhotoReason> _photos = [];
    private readonly List<LockState> _states = [];
    private readonly List<string> _unblocked = [];
    private int _blockRequests;
    private int _unblockRequests;

    private const string Code = "ABCD";

    public LockStateMachineTests()
    {
        _settingsPath = Path.Combine(Path.GetTempPath(), $"lockscreen-machine-{Guid.NewGuid():N}.json");
    }

    public void Dispose()
    {
        if (File.Exists(_settingsPath))
        {
            File.Delete(_settingsPath);
        }
    }

    private LockStateMachine BuildMachine(int maxMinutes = 60, bool configured = true, string combinationCode = "")
    {
        var store = new SettingsStore(_settingsPath);
        var settings = store.Load() with
        {
            Configured = configured,
            MaxDurationMinutes = maxMinutes,
        };
        store.Save(settings);

        var secrets = new SecretStore();
        if (combinationCode.Length > 0)
        {
            secrets.SetCombination([new KeyId(KeyIdMap.Shift), new KeyId(KeyIdMap.Control), KeyIdMap.Letter(combinationCode[0])]);
        }
        else
        {
            secrets.SetCode(Code.Select(KeyIdMap.Letter).ToList());
        }

        var machine = new LockStateMachine(_time, store, secrets, new PhotoPolicy(_time), _permissions);
        machine.PhotoRequested += r => _photos.Add(r);
        machine.StateChanged += s => _states.Add(s);
        machine.UnblockedWithReason += r => _unblocked.Add(r);
        machine.BlockRequested += () => _blockRequests++;
        machine.UnblockRequested += () => _unblockRequests++;
        return machine;
    }

    private static void EnterBlocked(LockStateMachine m, FakeTimeProvider time)
    {
        m.StartCountdown();
        time.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(LockState.Blocked, m.State);
    }

    private static void TypeCode(LockStateMachine m, string code)
    {
        foreach (var c in code)
        {
            m.OnInput(new InputEvent(InputKind.KeyPressed, KeyIdMap.Letter(c), 0));
            m.OnInput(new InputEvent(InputKind.KeyReleased, KeyIdMap.Letter(c), 0));
        }
        m.OnInput(new InputEvent(InputKind.KeyPressed, new KeyId(KeyIdMap.Enter), 0));
        m.OnInput(new InputEvent(InputKind.KeyReleased, new KeyId(KeyIdMap.Enter), 0));
    }

    [Fact]
    public void Countdown_cancelled_returns_Free()
    {
        var m = BuildMachine();
        Assert.Equal(LockState.Free, m.State);

        m.StartCountdown();
        Assert.Equal(LockState.Countdown, m.State);

        m.CancelCountdown();
        Assert.Equal(LockState.Free, m.State);

        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(LockState.Free, m.State);
        Assert.Equal(0, _blockRequests);
    }

    [Fact]
    public void Blocked_only_after_all_keys_released()
    {
        // Review Focus 1 (F8) : modificateur encore enfoncé au passage countdown → await release
        var m = BuildMachine();
        m.StartCountdown();
        m.OnInput(new InputEvent(InputKind.KeyPressed, new KeyId(KeyIdMap.Shift), 0));
        _time.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(LockState.AwaitRelease, m.State);
        Assert.Equal(0, _blockRequests);

        m.OnInput(new InputEvent(InputKind.KeyReleased, new KeyId(KeyIdMap.Shift), 0));
        Assert.Equal(LockState.Blocked, m.State);
        Assert.Equal(1, _blockRequests);
    }

    [Fact]
    public void Block_refused_when_permission_denied()
    {
        // Review Focus 5 : permission refusée → jamais de blocage
        _permissions.Status = PermissionStatus.Denied;
        var m = BuildMachine();
        m.StartCountdown();
        _time.Advance(TimeSpan.FromSeconds(3));

        Assert.Equal(LockState.Free, m.State);
        Assert.Equal(0, _blockRequests);
        Assert.Equal(1, _unblockRequests);
        Assert.Contains("Error:PermissionsDenied", _unblocked);
    }

    [Fact]
    public void FirstPress_key_or_mouse_after_3s()
    {
        var m = BuildMachine();
        EnterBlocked(m, _time);

        m.OnInput(new InputEvent(InputKind.KeyPressed, KeyIdMap.Letter('A'), 0));
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Empty(_photos);
        _time.Advance(TimeSpan.FromSeconds(1.001));
        Assert.Equal([PhotoReason.FirstPress], _photos);

        m.OnInput(new InputEvent(InputKind.KeyReleased, KeyIdMap.Letter('A'), 0));
        _time.Advance(TimeSpan.FromSeconds(10)); // laisse passer la cadence
        m.OnInput(new InputEvent(InputKind.MousePressed, null, 1));
        _time.Advance(TimeSpan.FromSeconds(3.001));
        Assert.Equal([PhotoReason.FirstPress, PhotoReason.FirstPress], _photos);
    }

    [Fact]
    public void Unlock_within_3s_cancels_firstpress_photo()
    {
        // Review Focus 4 (F17) : succès pendant le différé 3 s → aucune photo
        var m = BuildMachine();
        EnterBlocked(m, _time);

        // premier appui (arme la capture F17), puis saisie du reste du code dans les 3 s
        m.OnInput(new InputEvent(InputKind.KeyPressed, KeyIdMap.Letter('A'), 0));
        m.OnInput(new InputEvent(InputKind.KeyReleased, KeyIdMap.Letter('A'), 0));
        TypeCode(m, "BCD"); // buffer = [A,B,C,D] → code valide, déverrouille dans les 3 s

        Assert.Equal(LockState.Free, m.State);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Empty(_photos);
        Assert.Contains("Manual", _unblocked);
    }

    [Fact]
    public void Unlock_by_combination_without_enter()
    {
        var m = BuildMachine(combinationCode: "K");
        EnterBlocked(m, _time);

        m.OnInput(new InputEvent(InputKind.KeyPressed, new KeyId(KeyIdMap.Shift), 0));
        m.OnInput(new InputEvent(InputKind.KeyPressed, new KeyId(KeyIdMap.Control), 0));
        m.OnInput(new InputEvent(InputKind.KeyPressed, KeyIdMap.Letter('K'), 0));

        Assert.Equal(LockState.Free, m.State);
        Assert.Equal(1, _unblockRequests);
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Empty(_photos);
    }

    [Fact]
    public void Wrong_code_stays_Blocked_with_photo()
    {
        var m = BuildMachine();
        EnterBlocked(m, _time);

        TypeCode(m, "ABCE");

        Assert.Equal(LockState.Blocked, m.State);
        Assert.Contains(PhotoReason.WrongCodeEnter, _photos);
    }

    [Fact]
    public void Escape_raises_photo()
    {
        var m = BuildMachine();
        EnterBlocked(m, _time);

        m.OnInput(new InputEvent(InputKind.KeyPressed, KeyIdMap.Letter('A'), 0));
        m.OnInput(new InputEvent(InputKind.KeyReleased, KeyIdMap.Letter('A'), 0));
        m.OnInput(new InputEvent(InputKind.KeyPressed, new KeyId(KeyIdMap.Escape), 0));

        Assert.Contains(PhotoReason.EscapeMidEntry, _photos);
        Assert.Equal(LockState.Blocked, m.State);
    }

    [Fact]
    public void Abandon_5s_raises_photo()
    {
        // F15 « abandon 5 s » + F16 cadence : la photo d'abandon n'est audible que si la
        // photo précédente a ≥ 7 s. Scénario : photo WrongCodeEnter à t0, nouvelle frappe à
        // t0+6 → FirstPress à t0+9 bloqué par la cadence (9 s < 10 s), abandon à t0+11 audible.
        var m = BuildMachine();
        EnterBlocked(m, _time);

        TypeCode(m, "ABCE");
        Assert.Contains(PhotoReason.WrongCodeEnter, _photos);

        _time.Advance(TimeSpan.FromSeconds(6));
        m.OnInput(new InputEvent(InputKind.KeyPressed, KeyIdMap.Letter('A'), 0));
        _time.Advance(TimeSpan.FromSeconds(5.001));

        Assert.Contains(PhotoReason.AbandonFiveSeconds, _photos);
        Assert.Equal(LockState.Blocked, m.State);
    }

    [Fact]
    public void AutoUnlock_after_max_duration()
    {
        var m = BuildMachine(maxMinutes: 1);
        EnterBlocked(m, _time);

        _time.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromMilliseconds(1));

        Assert.Equal(LockState.Free, m.State);
        Assert.Contains("AutoUnlock", _unblocked);
        Assert.Equal(1, _unblockRequests);
    }

    [Fact]
    public void ForceUnblock_from_Blocked()
    {
        var m = BuildMachine();
        EnterBlocked(m, _time);

        m.ForceUnblock("Test");

        Assert.Equal(LockState.Free, m.State);
        Assert.Equal(1, _unblockRequests);
        Assert.Contains("Error:Test", _unblocked);
    }

    [Fact]
    public void StartCountdown_refused_when_NotConfigured()
    {
        var m = BuildMachine(configured: false);
        Assert.Equal(LockState.NotConfigured, m.State);

        m.StartCountdown();
        Assert.Equal(LockState.NotConfigured, m.State);
    }

    [Fact]
    public void MarkConfigured_transitions_NotConfigured_to_Free()
    {
        // Task 11 : l'assistant vient de terminer la configuration — la machine doit
        // passer en Free sans redemander un redémarrage (F1–F5 : « aucun blocage tant
        // que non configuré », puis verrouillage possible dès la configuration finie)
        var store = new SettingsStore(_settingsPath);
        store.Save(store.Load() with { Configured = false });

        var secrets = new SecretStore();
        secrets.SetCode([KeyIdMap.Letter('A'), KeyIdMap.Letter('B'), KeyIdMap.Letter('C'), KeyIdMap.Letter('D')]);

        var machine = new LockStateMachine(_time, store, secrets, new PhotoPolicy(_time), _permissions);
        machine.StateChanged += s => _states.Add(s);
        Assert.Equal(LockState.NotConfigured, machine.State);

        // l'assistant enregistre les secrets + Configured=true, puis bascule la machine
        store.Save(store.Load() with { Configured = true });
        machine.MarkConfigured();

        Assert.Equal(LockState.Free, machine.State);
        Assert.Contains(LockState.Free, _states);
    }

    [Fact]
    public void MarkConfigured_noop_when_already_Free()
    {
        var m = BuildMachine(configured: true);
        Assert.Equal(LockState.Free, m.State);

        m.MarkConfigured();

        Assert.Equal(LockState.Free, m.State);
    }

    [Fact]
    public void MarkConfigured_noop_when_store_not_configured()
    {
        // garde : l'assistant n'a pas enregistré → la machine reste bloquée à NotConfigured
        var m = BuildMachine(configured: false);
        Assert.Equal(LockState.NotConfigured, m.State);

        m.MarkConfigured();

        Assert.Equal(LockState.NotConfigured, m.State);
    }

    [Fact]
    public void StartCountdown_ignored_in_Countdown()
    {
        // Review Focus 6 : pas de double countdown — un seul timer, pas de re-déclenchement
        var m = BuildMachine();
        m.StartCountdown();
        m.StartCountdown();
        Assert.Equal(LockState.Countdown, m.State);

        _time.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(LockState.Blocked, m.State); // aucune touche tenue : Blocked direct (plan Task 7)
        _time.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(LockState.Blocked, m.State);
        Assert.Equal(1, _blockRequests); // le timer ne s'est pas relancé
    }

    [Fact]
    public void Photo_cadence_10s_applied()
    {
        var m = BuildMachine();
        EnterBlocked(m, _time);

        // séquence 1
        m.OnInput(new InputEvent(InputKind.KeyPressed, KeyIdMap.Letter('A'), 0));
        m.OnInput(new InputEvent(InputKind.KeyReleased, KeyIdMap.Letter('A'), 0));
        // séquence 2 immédiatement après
        m.OnInput(new InputEvent(InputKind.KeyPressed, KeyIdMap.Letter('B'), 0));
        m.OnInput(new InputEvent(InputKind.KeyReleased, KeyIdMap.Letter('B'), 0));

        _time.Advance(TimeSpan.FromSeconds(3.001));

        // les deux captatures sont demandées mais la cadence 10 s n'en laisse passer qu'une
        Assert.Equal([PhotoReason.FirstPress], _photos);
    }
}