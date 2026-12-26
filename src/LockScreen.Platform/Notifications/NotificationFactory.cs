using System.Runtime.InteropServices;

namespace LockScreen.Platform.Notifications;

/// <summary>
/// Choisit le service de notification selon l'OS. Sous Windows, le toast WinRT vit dans
/// LockScreen.Platform.WinRT (buildé uniquement sur hôte Windows — CsWinRT non exécutable sous
/// macOS) ; Platform ne peut pas le référencer (direction de dépendance), d'où le chargement
/// par réflexion. Assemblée absente ⇒ no-op silencieux.
/// </summary>
public static class NotificationFactory
{
    public static INotificationService Create()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var type = Type.GetType("LockScreen.Platform.WinRT.WinrtToastService, LockScreen.Platform.WinRT");
            if (type is not null && Activator.CreateInstance(type) is INotificationService service)
            {
                return service;
            }
        }

        return RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            ? new UnUserNotificationCenterService()
            : new NoOpNotificationService();
    }
}