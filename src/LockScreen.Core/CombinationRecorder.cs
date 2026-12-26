namespace LockScreen.Core;

/// <summary>
/// Capture d'une combinaison « modificateurs + touche » pour l'assistant (F1) :
/// enregistre les modificateurs maintenus, complète sur la première touche
/// non-modificatrice (au moins 2 modificateurs distincts exigés, sinon signalé
/// incomplet), Échap annule. Aucun caractère n'est comparé ni journalisé : codes uniquement.
/// </summary>
public sealed class CombinationRecorder
{
    private readonly List<KeyId> _modifiers = [];

    /// <summary>Combinaison complète capturée (≥2 modificateurs + 1 touche) ; état remis à zéro.</summary>
    public event Action<IReadOnlyList<KeyId>>? Completed;

    /// <summary>Touche pressée sans assez de modificateurs : la capture reste en cours.</summary>
    public event Action? IncompleteKey;

    /// <summary>Échap : capture annulée et état remis à zéro.</summary>
    public event Action? Cancelled;

    public void Feed(InputEvent e)
    {
        if (e.Kind != InputKind.KeyPressed || e.Key is not { } key)
        {
            return;
        }

        if (key.Value == KeyIdMap.Escape)
        {
            Reset();
            Cancelled?.Invoke();
            return;
        }

        if (KeyIdMap.IsModifier(key))
        {
            if (!_modifiers.Contains(key))
            {
                _modifiers.Add(key);
            }

            return;
        }

        if (_modifiers.Count < 2)
        {
            IncompleteKey?.Invoke();
            return;
        }

        var sequence = _modifiers.Concat([key]).ToArray();
        Reset();
        Completed?.Invoke(sequence);
    }

    public void Reset() => _modifiers.Clear();
}