using LockScreen.Core;

namespace LockScreen.Core.Tests.Fakes;

/// <summary>Horloge pilotée à la main pour les tests Core (aucun OS, aucun thread).</summary>
public sealed class FakeTimeProvider : TimeProvider
{
    private readonly List<FakeTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>Avance l'horloge et déclenche les timers échés.</summary>
    public void Advance(TimeSpan delta)
    {
        _now += delta;
        foreach (var timer in _timers.ToArray())
        {
            timer.Tick(_now);
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(this, callback, state);
        timer.Arm(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    private void Unregister(FakeTimer timer) => _timers.Remove(timer);

    private sealed class FakeTimer : ITimer, IAsyncDisposable
    {
        private readonly FakeTimeProvider _owner;
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private DateTimeOffset _nextFire;
        private TimeSpan _period;
        private bool _disposed;
        private bool _armed;

        public FakeTimer(FakeTimeProvider owner, TimerCallback callback, object? state)
        {
            _owner = owner;
            _callback = callback;
            _state = state;
        }

        public void Arm(TimeSpan dueTime, TimeSpan period)
        {
            _period = period;
            _armed = dueTime >= TimeSpan.Zero;
            _nextFire = _owner._now + (dueTime < TimeSpan.Zero ? TimeSpan.Zero : dueTime);
        }

        public void Tick(DateTimeOffset now)
        {
            if (_disposed || !_armed || _nextFire > now)
            {
                return;
            }

            if (_period > TimeSpan.Zero)
            {
                _nextFire = now + _period;
            }
            else
            {
                Dispose();
            }

            _callback(_state);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (_disposed)
            {
                return false;
            }

            Arm(dueTime, period);
            return true;
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _armed = false;
            _owner.Unregister(this);
        }
    }
}