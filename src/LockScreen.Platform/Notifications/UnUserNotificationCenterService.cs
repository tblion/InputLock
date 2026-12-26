namespace LockScreen.Platform.Notifications;

/// <summary>
/// macOS : la livraison réelle passe par UNUserNotificationCenter, qui exige un bundle .app
/// signé (phase 5). Hors bundle (build de dev), on journalise puis no-op — mitigation documentée
/// du plan : tooltip/menu tray + messages en fenêtre couvrent le retour utilisateur.
/// </summary>
public sealed class UnUserNotificationCenterService : INotificationService
{
    public Task ShowAsync(string title, string body)
    {
        Console.WriteLine($"[toast macOS] {title} — {body} (no-op hors bundle .app ; UNUserNotificationCenter en phase 5)");
        return Task.CompletedTask;
    }
}