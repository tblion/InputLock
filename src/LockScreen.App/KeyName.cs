using LockScreen.Core;

namespace LockScreen.App;

/// <summary>
/// Noms lisibles des codes de touche pour l'AFFICHAGE de confirmation dans l'assistant et les
/// réglages (la spec exige de comparer des codes, jamais des caractères — ici on affiche des
/// noms de touches, aucun caractère n'est dérivé ni journalisé : F20 respecté). Les bases de
/// <see cref="KeyIdMap"/> sont privées : elles sont reconstruites à runtime via Letter('A')/Digit('0').
/// </summary>
internal static class KeyName
{
    private static readonly int LetterBase = KeyIdMap.Letter('A').Value;
    private static readonly int DigitBase = KeyIdMap.Digit('0').Value;

    public static string Describe(KeyId key)
    {
        if (KeyIdMap.IsModifier(key))
        {
            return key.Value switch
            {
                KeyIdMap.Shift => "Maj",
                KeyIdMap.Control => "Ctrl",
                KeyIdMap.Alt => "Alt",
                KeyIdMap.Super => "Super",
                _ => "?",
            };
        }

        if (key.Value == KeyIdMap.Escape)
        {
            return "Échap";
        }

        if (key.Value == KeyIdMap.Enter)
        {
            return "Entrée";
        }

        // comparaisons booléennes : LetterBase/DigitBase sont des champs static readonly,
        // pas des constantes de compilation (les motifs de plage exigent des constantes)
        if (key.Value >= LetterBase && key.Value <= LetterBase + 25)
        {
            return ((char)('A' + key.Value - LetterBase)).ToString();
        }

        if (key.Value >= DigitBase && key.Value <= DigitBase + 9)
        {
            return ((char)('0' + key.Value - DigitBase)).ToString();
        }

        return "?";
    }

    /// <summary>Séquence lisible ex. « Maj + Ctrl + L » (combinaison/raccourci seulement).</summary>
    public static string DescribeSequence(IReadOnlyList<KeyId> sequence) =>
        string.Join(" + ", sequence.Select(Describe));
}