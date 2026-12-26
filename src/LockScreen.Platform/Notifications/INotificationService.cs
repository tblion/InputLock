namespace LockScreen.Platform.Notifications;

/// <summary>Toasts natifs par OS (spec F12 : verrouillage, déverrouillage, photos).</summary>
public interface INotificationService
{
    Task ShowAsync(string title, string body);
}