using LockScreen.Core;
using SharpHook.Data;

namespace LockScreen.Platform;

/// <summary>
/// Mappe les codes de touche SharpHook vers l'espace de codes abstrait <see cref="KeyIdMap"/>.
/// Left/Right sont fusionnés (spec), NumPadEnter rejoint Entrée, les codes inconnus donnent
/// null (la machine les ignore). Aucun caractère n'est comparé ni journalisé : codes uniquement.
/// </summary>
public static class SharpHookKeyMap
{
    public static KeyId? Map(KeyCode code) => code switch
    {
        KeyCode.VcEscape => new KeyId(KeyIdMap.Escape),
        KeyCode.VcEnter or KeyCode.VcNumPadEnter => new KeyId(KeyIdMap.Enter),
        KeyCode.VcLeftShift or KeyCode.VcRightShift => new KeyId(KeyIdMap.Shift),
        KeyCode.VcLeftControl or KeyCode.VcRightControl => new KeyId(KeyIdMap.Control),
        KeyCode.VcLeftAlt or KeyCode.VcRightAlt => new KeyId(KeyIdMap.Alt),
        KeyCode.VcLeftMeta or KeyCode.VcRightMeta => new KeyId(KeyIdMap.Super),
        >= KeyCode.VcA and <= KeyCode.VcZ => KeyIdMap.Letter((char)('A' + ((int)code - (int)KeyCode.VcA))),
        >= KeyCode.Vc1 and <= KeyCode.Vc9 => KeyIdMap.Digit((char)('1' + ((int)code - (int)KeyCode.Vc1))),
        KeyCode.Vc0 => KeyIdMap.Digit('0'),
        _ => null,
    };
}