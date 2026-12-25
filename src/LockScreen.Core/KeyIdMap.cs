namespace LockScreen.Core;

/// <summary>
/// Source UNIQUE des constantes de codes de touche (plan Task 3).
/// Platform mappe les codes natifs (SharpHook etc.) vers ces constantes ;
/// Left/Right sont fusionnés côté Platform.
/// </summary>
public static class KeyIdMap
{
    public const int Escape = 1;
    public const int Enter = 28;
    public const int Shift = 20;
    public const int Control = 30;
    public const int Alt = 31;
    public const int Super = 32;

    private const int LetterBase = 41; // 'A'..'Z' → 41..66
    private const int DigitBase = 70;  // '0'..'9' → 70..79

    public static KeyId Letter(char c) => new(LetterBase + (c - 'A'));

    public static KeyId Digit(char c) => new(DigitBase + (c - '0'));

    public static bool IsModifier(KeyId k) =>
        k.Value is Shift or Control or Alt or Super;

    /// <summary>Lettres et chiffres de la ligne principale uniquement (buffer du code).</summary>
    public static bool IsMainRowLetterOrDigit(KeyId k) =>
        k.Value is >= LetterBase and <= LetterBase + 25 or >= DigitBase and <= DigitBase + 9;
}