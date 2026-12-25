using LockScreen.Core;

namespace LockScreen.Core.Tests.Fakes;

/// <summary>
/// Horloge pilotée à la main pour les tests Core (aucun OS, aucun thread).
/// <see cref="Advance"/> déclenche les timers dans l'ordre de leur échéance,
/// avec l'horloge positionnée à l'instant d'échéance (sémantique TimeProvider correcte :
/// les callbacks voient l'heure exacte de leur déclenchement).
/// </summary>
public sealed class FakeTimeProvider : TimeProvider
{
    private readonly List<FakeTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>Avance l'horloge en déclenchant les timers échus, échéance par échéance.</summary>
    public void Advance(TimeSpan delta)
    {
        var target = _now + delta;
        while (true)
        {
            FakeTimer? next = null;
            foreach (var timer in _timers)
            {
                if (!timer.IsArmed || timer.NextFire > target)
                {
                    continue;
                }

                if (next is null || timer.NextFire < next.NextFire)
                {
                    next = timer;
                }
            }

            if (next is null)
            {
                break;
            }

            _now = next.NextFire;
            next.Fire();
        }

        _now = target;
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(this, callback, state);
        timer.Arm(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    private sealed class FakeTimer : ITimer, IAsyncDisposable
    {
        private readonly FakeTimeProvider _owner;
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private TimeSpan _period;
        private bool _disposed;

        public FakeTimer(FakeTimeProvider owner, TimerCallback callback, object? state)
        {
            _owner = owner;
            _callback = callback;
            _state = state;
        }

        public bool IsArmed { get; private set; }

        public DateTimeOffset NextFire { get; private set; }

        public void Arm(TimeSpan dueTime, TimeSpan period)
        {
            _period = period;
            IsArmed = dueTime >= TimeSpan.Zero;
            NextFire = _owner._now + (dueTime < TimeSpan.Zero ? TimeSpan.Zero : dueTime);
        }

        public void Fire()
        {
            if (_disposed || !IsArmed)
            {
                return;
            }

            if (_period > TimeSpan.Zero)
            {
                NextFire = _owner._now + _period;
            }
            else
            {
                IsArmed = false;
                _disposed = true;
                _owner._timers.Remove(this);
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

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            IsArmed = false;
            _owner._timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}