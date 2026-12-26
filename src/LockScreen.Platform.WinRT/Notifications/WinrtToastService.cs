using LockScreen.Platform.Notifications;
using System.Security;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace LockScreen.Platform.WinRT;

/// <summary>
/// Toast Windows via CsWinRT. L'AppUserModelID doit être enregistré (raccourci du menu Démarrer
/// / registre) pour une attribution correcte — phase 5 ; le notifier fonctionne sans enregistrement
/// (attribution au processus). Échec de toast jamais fatal.
/// </summary>
public sealed class WinrtToastService : INotificationService
{
    public const string AppUserModelId = "LockScreen.App";

    public Task ShowAsync(string title, string body)
    {
        try
        {
            var xml = "<toast><visual><binding template=\"ToastGeneric\">" +
                      $"<text>{SecurityElement.Escape(title)}</text>" +
                      $"<text>{SecurityElement.Escape(body)}</text>" +
                      "</binding></visual></toast>";

            var document = new XmlDocument();
            document.LoadXml(xml);

            ToastNotificationManager.CreateToastNotifier(AppUserModelId)
                .Show(new ToastNotification(document));
        }
        catch (Exception)
        {
            // un toast raté ne doit jamais faire tomber l'application
        }

        return Task.CompletedTask;
    }
}
