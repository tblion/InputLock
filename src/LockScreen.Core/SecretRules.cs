namespace LockScreen.Core;

/// <summary>Règles de validité des secrets (F1 : assistant premier lancement).</summary>
public static class SecretRules
{
    /// <summary>Code : 4 à 32 codes de la ligne principale.</summary>
    public static bool IsValidCode(IReadOnlyList<KeyId> code) =>
        code.Count is >= 4 and <= 32 && code.All(KeyIdMap.IsMainRowLetterOrDigit);

    /// <summary>Combinaison : au moins 2 modificateurs distincts en tête, puis 1 touche non-modificatrice.</summary>
    public static bool IsValidCombination(IReadOnlyList<KeyId> seq)
    {
        var i = 0;
        var modifiers = new HashSet<KeyId>();
        while (i < seq.Count && KeyIdMap.IsModifier(seq[i]))
        {
            modifiers.Add(seq[i]);
            i++;
        }

        return modifiers.Count >= 2 && i == seq.Count - 1;
    }
}