namespace LockScreen.Core;

/// <summary>États du verrouillage (machine à états, spec).</summary>
public enum LockState
{
    NotConfigured,
    Free,
    Countdown,
    AwaitRelease,
    Blocked,
}

/// <summary>Code de touche abstrait (comparaison par code, jamais par caractère).</summary>
public readonly record struct KeyId(int Value);

/// <summary>Nature d'un événement d'entrée brut (provenance du hook).</summary>
public enum InputKind
{
    KeyPressed,
    KeyReleased,
    MousePressed,
    MouseReleased,
    MouseMoved,
    MouseWheel,
    MouseDragged,
}

/// <summary>Événement d'entrée brut tel que remonté par le hook.</summary>
public readonly record struct InputEvent(InputKind Kind, KeyId? Key, int MouseButton);

/// <summary>Motif de demande de photo (F14–F17).</summary>
public enum PhotoReason
{
    FirstPress,
    WrongCodeEnter,
    EscapeMidEntry,
    AbandonFiveSeconds,
}

/// <summary>Type de permission système vérifiée.</summary>
public enum PermissionKind
{
    Accessibility,
    InputMonitoring,
    Camera,
}

/// <summary>État d'une permission.</summary>
public enum PermissionStatus
{
    Granted,
    Denied,
    Unknown,
}