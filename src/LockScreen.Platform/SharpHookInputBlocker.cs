using LockScreen.Core;
using System.Threading.Channels;
using SharpHook;
using SharpHook.Data;

namespace LockScreen.Platform;

/// <summary>
/// Blocage global clavier/souris via SharpHook SimpleGlobalHook (portage du prototype phase 1,
/// validé macOS arm64 et Windows arm64). La décision de blocage est prise de façon SYNCHRONE
/// dans le handler du hook (SuppressEvent) ; aucun E/S dans le handler : les événements sont
/// publiés dans un Channel consommé hors thread du hook.
/// </summary>
public sealed class SharpHookInputBlocker : IInputBlocker
{
    private const int NotBlocked = 0;
    private const int Blocked = 1;

    private readonly SimpleGlobalHook _hook = new();
    private readonly Channel<InputEvent> _events = Channel.CreateUnbounded<InputEvent>();

    private int _blocked = NotBlocked;
    private int _disposed;
    private int _consumerStarted;
    private TaskCompletionSource<bool>? _started;
    private Task? _listening;

    public event Action<InputEvent>? Input;

    public SharpHookInputBlocker()
    {
        _hook.KeyPressed += (_, e) => HandleKey(e.Data.KeyCode, InputKind.KeyPressed, e);
        _hook.KeyReleased += (_, e) => HandleKey(e.Data.KeyCode, InputKind.KeyReleased, e);
        _hook.MousePressed += (_, e) => HandleMouse(e.Data.Button, InputKind.MousePressed, e);
        _hook.MouseReleased += (_, e) => HandleMouse(e.Data.Button, InputKind.MouseReleased, e);
        _hook.MouseMoved += (_, e) => HandleMouse(e.Data.Button, InputKind.MouseMoved, e);
        _hook.MouseDragged += (_, e) => HandleMouse(e.Data.Button, InputKind.MouseDragged, e);
        _hook.MouseWheel += (_, e) => Handle(e, new InputEvent(InputKind.MouseWheel, null, 0));

        // branché une seule fois : complète toujours la tentative la plus récente
        _hook.HookEnabled += (_, _) => _started?.TrySetResult(true);
    }

    /// <summary>
    /// Démarre le hook sur un thread dédié (SimpleGlobalHook.Run bloque le thread appelant ;
    /// le run loop du thread hôte suffit sur macOS) et le consommateur du Channel.
    /// La tâche rendue échoue si le hook ne peut pas s'installer (permissions manquantes).
    /// Relançable après un échec (permissions accordées entre-temps) : Run() est réarmable
    /// (IsRunning remis à false en cas d'échec) ; sans effet si le hook tourne déjà ; le
    /// consommateur du Channel ne démarre qu'une fois.
    /// </summary>
    public Task StartListeningAsync(CancellationToken ct)
    {
        if (_hook.IsRunning)
        {
            return Task.CompletedTask; // déjà en écoute : succès immédiat
        }

        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _started = started;

        if (Interlocked.Exchange(ref _consumerStarted, 1) == 0)
        {
            _ = Task.Run(ConsumeAsync);
        }

        _listening = Task.Run(() =>
        {
            try
            {
                _hook.Run();
            }
            catch (Exception ex)
            {
                // HookException (permissions) mais aussi InvalidOperationException si déjà lancé :
                // toute exception doit résoudre la tâche rendue, sinon l'await reste bloqué
                started.TrySetException(ex);
            }
        });

        ct.Register(() =>
        {
            try
            {
                _hook.Stop();
            }
            catch (Exception)
            {
                // l'arrêt de secours ne doit jamais propager
            }
        });

        return started.Task;
    }

    public void Block() => Volatile.Write(ref _blocked, Blocked);

    /// <summary>Idempotent ; ne lance jamais (spécification).</summary>
    public void Unblock() => Volatile.Write(ref _blocked, NotBlocked);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Unblock();
        _events.Writer.TryComplete();
        try
        {
            _hook.Stop();
        }
        catch (Exception)
        {
            // la sortie ne doit jamais planter sur un hook déjà arrêté
        }
    }

    private void HandleKey(KeyCode code, InputKind kind, KeyboardHookEventArgs e)
    {
        if (IsBlocked())
        {
            e.SuppressEvent = true;
        }

        Handle(e, new InputEvent(kind, SharpHookKeyMap.Map(code), 0));
    }

    private void HandleMouse(SharpHook.Data.MouseButton button, InputKind kind, MouseHookEventArgs e)
    {
        if (IsBlocked())
        {
            e.SuppressEvent = true;
        }

        Handle(e, new InputEvent(kind, null, (int)button));
    }

    private void Handle(object sender, InputEvent e)
    {
        // aucun E/S ici : simple publication vers le consommateur
        _ = _events.Writer.TryWrite(e);
    }

    private bool IsBlocked() => Volatile.Read(ref _blocked) != NotBlocked;

    private async Task ConsumeAsync()
    {
        await foreach (InputEvent e in _events.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            Input?.Invoke(e);
        }
    }
}