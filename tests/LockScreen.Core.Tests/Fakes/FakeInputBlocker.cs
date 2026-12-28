using LockScreen.Core;

namespace LockScreen.Core.Tests.Fakes;

/// <summary>Fake de blocage : compte les appels, jamais d'OS réel.</summary>
public sealed class FakeInputBlocker : IInputBlocker
{
    public event Action<InputEvent>? Input;

    public int BlockCount { get; private set; }
    public int UnblockCount { get; private set; }
    public bool IsBlocked { get; private set; }

    public Task StartListeningAsync(CancellationToken ct) => Task.CompletedTask;

    public Task StopListeningAsync() => Task.CompletedTask;

    public void Block()
    {
        BlockCount++;
        IsBlocked = true;
    }

    public void Unblock()
    {
        UnblockCount++;
        IsBlocked = false;
    }

    public void Raise(InputEvent e) => Input?.Invoke(e);

    public void Dispose()
    {
    }
}
