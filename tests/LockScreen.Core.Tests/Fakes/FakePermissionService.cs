using LockScreen.Core;

namespace LockScreen.Core.Tests.Fakes;

/// <summary>Fake permissions : statut paramétrable, compteur d'ouverture.</summary>
public sealed class FakePermissionService : IPermissionService
{
    public PermissionStatus Status { get; set; } = PermissionStatus.Granted;
    public int OpenCount { get; private set; }
    public PermissionKind? LastOpened { get; private set; }

    public PermissionStatus Check() => Status;

    public void OpenSystemSettings(PermissionKind kind)
    {
        OpenCount++;
        LastOpened = kind;
    }
}