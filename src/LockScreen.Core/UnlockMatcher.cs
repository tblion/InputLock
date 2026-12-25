namespace LockScreen.Core;

/// <summary>
/// Saisie du code de déverrouillage : buffer de codes de touche (ligne principale),
/// Entrée soumet, Échap en cours de saisie signale, abandon après 5 s sans frappe.
/// Le filtre « ligne principale » vit ici (filtre unique, Review Focus 2).
/// </summary>
public sealed class UnlockMatcher
{
    private readonly TimeProvider _time;
    private readonly List<KeyId> _buffer = [];
    private ITimer? _abandonTimer;

    public UnlockMatcher(TimeProvider time)
    {
        _time = time;
    }

    /// <summary>5 s sans frappe avec buffer non vide.</summary>
    public event Action? AbandonElapsed;

    /// <summary>Échap pendant une saisie en cours.</summary>
    public event Action? EscapeMidEntry;

    /// <summary>Code soumis par Entrée (buffer non vide).</summary>
    public event Action<IReadOnlyList<KeyId>>? Submitted;

    public IReadOnlyList<KeyId> Buffer => _buffer;

    /// <summary>Ignore les codes hors ligne principale (modificateurs inclus) ; route Échap.</summary>
    public void Feed(KeyId key)
    {
        if (key.Value == KeyIdMap.Escape)
        {
            if (_buffer.Count > 0)
            {
                Reset();
                EscapeMidEntry?.Invoke();
            }

            return;
        }

        if (KeyIdMap.IsModifier(key) || !KeyIdMap.IsMainRowLetterOrDigit(key))
        {
            return;
        }

        _buffer.Add(key);
        _abandonTimer ??= _time.CreateTimer(OnAbandonTick, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        _abandonTimer.Change(TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
    }

    /// <summary>Entrée : soumet le buffer puis le vide.</summary>
    public void Submit()
    {
        if (_buffer.Count == 0)
        {
            return;
        }

        var code = _buffer.ToArray();
        Reset();
        Submitted?.Invoke(code);
    }

    /// <summary>Vide le buffer sans relancer le timer.</summary>
    public void Reset()
    {
        _buffer.Clear();
        _abandonTimer?.Dispose();
        _abandonTimer = null;
    }

    private void OnAbandonTick(object? state)
    {
        if (_buffer.Count == 0)
        {
            return;
        }

        Reset();
        AbandonElapsed?.Invoke();
    }
}