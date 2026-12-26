namespace LockScreen.Platform.Notifications;

/// <summary>Linux X11 : pas de service de notification natif retenu (phase 4).</summary>
public sealed class NoOpNotificationService : INotificationService
{
    public Task ShowAsync(string title, string body) => Task.CompletedTask;
}