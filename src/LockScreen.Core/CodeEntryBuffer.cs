namespace LockScreen.Core;

/// <summary>
/// Saisie guidée d'un code (4–32 codes de la ligne principale) pour l'assistant et les
/// réglages : les codes de touche s'accumulent, Entrée soumet, Échap efface. Les
/// modificateurs et codes hors ligne principale sont rejetés (signalés, jamais stockés).
/// Aucun caractère n'est comparé ni journalisé : codes uniquement (F20).
/// </summary>
public sealed class CodeEntryBuffer
{
    private readonly List<KeyId> _buffer = [];

    /// <summary>Code soumis par Entrée (buffer vidé ; instantané indépendant).</summary>
    public event Action<IReadOnlyList<KeyId>>? Submitted;

    /// <summary>Échap pendant une saisie non vide : buffer effacé.</summary>
    public event Action? Cleared;

    /// <summary>Touche rejetée (modificateur ou hors ligne principale) ; rien n'est stocké.</summary>
    public event Action? RejectedKey;

    public IReadOnlyList<KeyId> Buffer => _buffer;

    public void Feed(InputEvent e)
    {
        if (e.Kind != InputKind.KeyPressed || e.Key is not { } key)
        {
            return;
        }

        if (key.Value == KeyIdMap.Escape)
        {
            if (_buffer.Count > 0)
            {
                _buffer.Clear();
                Cleared?.Invoke();
            }

            return;
        }

        if (key.Value == KeyIdMap.Enter)
        {
            if (_buffer.Count == 0)
            {
                return;
            }

            var code = _buffer.ToArray();
            _buffer.Clear();
            Submitted?.Invoke(code);
            return;
        }

        if (KeyIdMap.IsModifier(key) || !KeyIdMap.IsMainRowLetterOrDigit(key))
        {
            RejectedKey?.Invoke();
            return;
        }

        _buffer.Add(key);
    }

    public void Reset() => _buffer.Clear();
}