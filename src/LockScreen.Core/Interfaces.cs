namespace LockScreen.Core;

/// <summary>Blocage global clavier/souris (implémentation OS dans Platform).</summary>
public interface IInputBlocker : IDisposable
{
    event Action<InputEvent> Input;

    Task StartListeningAsync(CancellationToken ct);

    /// <summary>Arrête le hook puis attend la purge FIFO des entrées déjà publiées.</summary>
    Task StopListeningAsync();

    void Block();

    /// <summary>Idempotent ; ne lance jamais.</summary>
    void Unblock();
}

/// <summary>Accès caméra pour la capture JPEG.</summary>
public interface ICamera
{
    Task<bool> IsAvailableAsync(CancellationToken ct);

    /// <summary>Null en cas d'échec.</summary>
    Task<byte[]?> CaptureJpegAsync(CancellationToken ct);
}

/// <summary>Vérification et ouverture des permissions système.</summary>
public interface IPermissionService
{
    /// <summary>Agrégat : macOS = Accessibilité ET Input Monitoring.</summary>
    PermissionStatus Check();

    void OpenSystemSettings(PermissionKind kind);
}
