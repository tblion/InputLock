namespace LockScreen.Core;

/// <summary>
/// Mécanique de « accord » : modificateurs maintenus + une touche, sans Entrée.
/// Base commune à CombinationMatcher (F11) et ShortcutMatcher (F6).
/// </summary>
public abstract class ChordMatcherBase
{
    private readonly HashSet<KeyId> _expectedModifiers = [];
    private readonly HashSet<KeyId> _held = [];
    private KeyId _expectedKey;

    protected ChordMatcherBase()
    {
        _expectedKey = default;
    }

    /// <summary>Attendu : au moins 2 modificateurs distincts en tête, puis une touche non-modificatrice.</summary>
    public void SetExpected(IReadOnlyList<KeyId> sequence)
    {
        _expectedModifiers.Clear();
        foreach (var k in sequence)
        {
            if (KeyIdMap.IsModifier(k))
            {
                _expectedModifiers.Add(k);
            }
            else
            {
                _expectedKey = k;
                break; // la touche termine la séquence attendue
            }
        }
    }

    public void OnKeyPressed(KeyId k)
    {
        if (KeyIdMap.IsModifier(k))
        {
            _held.Add(k);
            return;
        }

        if (_held.SetEquals(_expectedModifiers) && k == _expectedKey && _expectedModifiers.Count >= 2)
        {
            OnMatch();
        }
    }

    public void OnKeyReleased(KeyId k) => _held.Remove(k);

    public void Reset() => _held.Clear();

    protected abstract void OnMatch();
}

/// <summary>Déverrouillage par combinaison secrète (F11), sans Entrée.</summary>
public sealed class CombinationMatcher : ChordMatcherBase
{
    public event Action? Matched;

    protected override void OnMatch() => Matched?.Invoke();
}

/// <summary>Raccourci global de verrouillage (F6).</summary>
public sealed class ShortcutMatcher : ChordMatcherBase
{
    public event Action? Hit;

    protected override void OnMatch() => Hit?.Invoke();
}