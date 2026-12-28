using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace LockScreen.App;

/// <summary>
/// Application tray-only (plan Task 10/11) : aucune fenêtre ouverte au démarrage — le processus
/// vit par la run loop + l'icône tray ; « Quitter » ferme explicitement via Shutdown().
/// ShutdownMode doit être OnExplicitShutdown : avec le défaut (OnLastWindowClose), fermer la
/// dernière fenêtre tuerait l'app alors que l'icône tray vit encore (ruling Task 10 ; le spike
/// survivait grâce à sa fenêtre visible — ici plus aucune fenêtre n'est obligatoire).
/// Pure code (pas d'App.axaml ; les fenêtres appliquent leur thème localement si nécessaire).
/// </summary>
public sealed class App : Application
{
    private AppServices? _services;
    private AssistantWindow? _assistant;
    private SettingsWindow? _settings;

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }

        _services = new AppServices();
        _services.SettingsRequested += OnSettingsRequested;
        _services.AssistantRequested += OnAssistantRequested;
        var tray = new TrayIconService(this);
        _services.Initialize(tray);
        base.OnFrameworkInitializationCompleted();
    }

    private void OnSettingsRequested()
    {
        // Instance unique : une fenêtre déjà ouverte est simplement ramenée au premier plan
        if (_settings is { IsVisible: true })
        {
            _settings.Activate();
            return;
        }

        _settings = new SettingsWindow(_services!);
        _settings.Closed += (_, _) => _settings = null;
        _settings.Show();
    }

    private void OnAssistantRequested()
    {
        // Instance unique : l'assistant n'a de sens que tant que la configuration n'est pas faite
        if (_assistant is { IsVisible: true })
        {
            _assistant.Activate();
            return;
        }

        _assistant = new AssistantWindow(_services!);
        _assistant.Closed += (_, _) => _assistant = null;
        _assistant.Show();
    }
}
