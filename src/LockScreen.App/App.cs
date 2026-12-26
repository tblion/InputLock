using Avalonia;

namespace LockScreen.App;

/// <summary>
/// Application tray-only (plan Task 10) : aucune fenêtre ouverte au démarrage — le processus
/// vit par la run loop + l'icône tray ; « Quitter » ferme explicitement via Shutdown().
/// Pure code (pas d'App.axaml : aucun style ni ressource nécessaire — ruling ledger Task 10).
/// </summary>
public sealed class App : Application
{
    private AppServices? _services;

    public override void OnFrameworkInitializationCompleted()
    {
        _services = new AppServices();
        _services.SettingsRequested += OnSettingsRequested;
        var tray = new TrayIconService(this);
        _services.Initialize(tray);
        base.OnFrameworkInitializationCompleted();
    }

    private void OnSettingsRequested()
    {
        // Task 11 : ouvre SettingsWindow
    }
}