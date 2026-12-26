using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using LockScreen.Core;

namespace LockScreen.App;

/// <summary>
/// Icône tray + menu natif (pattern validé par le spike macOS 27.3.1, Task 1) :
/// icône template obligatoire sur menu bar sombre ; l'item de status peut être replié
/// dans le débordement macOS sur écran à encoche (comportement système, rien à coder).
/// TrayIcon.Clicked n'est pas utilisé (non levé sur macOS — spike) : interaction = menu.
/// </summary>
public sealed class TrayIconService
{
    private readonly TrayIcon _tray;
    private readonly NativeMenuItem _stateItem;
    private readonly NativeMenuItem _lockItem;
    private readonly NativeMenuItem _cancelItem;
    private bool _platformMessageActive;

    public event Action? LockRequested;
    public event Action? CancelRequested;
    public event Action? AssistantRequested;
    public event Action? SettingsRequested;
    public event Action? QuitRequested;

    public TrayIconService(Application app)
    {
        var stream = AssetLoader.Open(new Uri("avares://LockScreen.App/assets/tray.png"));

        _stateItem = new NativeMenuItem("État : …") { IsEnabled = false };

        _lockItem = new NativeMenuItem("Verrouiller");
        _lockItem.Click += (_, _) => LockRequested?.Invoke();

        _cancelItem = new NativeMenuItem("Annuler le compte à rebours") { IsEnabled = false };
        _cancelItem.Click += (_, _) => CancelRequested?.Invoke();

        var assistantItem = new NativeMenuItem("Assistant…");
        assistantItem.Click += (_, _) => AssistantRequested?.Invoke();

        var settingsItem = new NativeMenuItem("Réglages…");
        settingsItem.Click += (_, _) => SettingsRequested?.Invoke();

        var quitItem = new NativeMenuItem("Quitter");
        quitItem.Click += (_, _) => QuitRequested?.Invoke();

        var menu = new NativeMenu();
        menu.Items.Add(_stateItem);
        menu.Items.Add(assistantItem);
        menu.Items.Add(_lockItem);
        menu.Items.Add(_cancelItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(quitItem);

        _tray = new TrayIcon
        {
            Icon = new WindowIcon(stream),
            ToolTipText = "LockScreen",
            Menu = menu,
        };

        // Icône template : le système colore la silhouette selon clair/sombre (ruling Task 1)
        MacOSProperties.SetIsTemplateIcon(_tray, true);

        TrayIcon.SetIcons(app, new TrayIcons { _tray });
    }

    /// <summary>Met à jour libellé + tooltip selon l'état (thread UI attendu).
    /// Sans effet tant qu'un message plateau est actif (Linux, hook KO) : il prime sur l'état.</summary>
    public void SetState(LockState state)
    {
        if (_platformMessageActive)
        {
            return;
        }

        var label = LabelFor(state);
        _stateItem.Header = "État : " + label;
        _lockItem.IsEnabled = true; // réactive « Verrouiller » après un message plateau levé
        _cancelItem.IsEnabled = state == LockState.Countdown;
        _tray.ToolTipText = "LockScreen — " + label;
    }

    /// <summary>Message plateau fixe (Linux : « blocage indisponible ici », hook KO, …).</summary>
    public void SetPlatformMessage(string message)
    {
        _platformMessageActive = true;
        _stateItem.Header = message;
        _lockItem.IsEnabled = false;
        _cancelItem.IsEnabled = false;
        _tray.ToolTipText = "LockScreen — " + message;
    }

    /// <summary>Lève le message plateau ; l'appelant enchaîne sur SetState pour restaurer l'affichage.</summary>
    public void ClearPlatformMessage() => _platformMessageActive = false;

    public static string LabelFor(LockState state) => state switch
    {
        LockState.NotConfigured => "Non configuré",
        LockState.Free => "Libre",
        LockState.Countdown => "Verrouillage dans 3 s…",
        LockState.AwaitRelease => "Relâchez les touches…",
        LockState.Blocked => "Verrouillé",
        _ => "?",
    };
}