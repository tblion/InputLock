using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Media.Imaging;

namespace LockScreen.SpikeTray;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<SpikeApp>()
            .UsePlatformDetect()
            .LogToTrace();
}

public class SpikeApp : Application
{
    public override void OnFrameworkInitializationCompleted()
    {

        // Icône monochrome 22x22 embarquée via ressource Avalonia
        var stream = AssetLoader.Open(new Uri("avares://LockScreen.SpikeTray/assets/tray.png"));
        var icon = new WindowIcon(stream);

        var stateItem = new NativeMenuItem("État : Libre") { IsEnabled = false };
        var lockItem = new NativeMenuItem("Verrouiller");
        lockItem.Click += (_, _) => stateItem.Header = "État : Verrouillé (simulé)";
        var quitItem = new NativeMenuItem("Quitter");
        quitItem.Click += (_, _) => Environment.Exit(0);

        var menu = new NativeMenu();
        menu.Items.Add(stateItem);
        menu.Items.Add(lockItem);
        menu.Items.Add(quitItem);

        var tray = new TrayIcon
        {
            Icon = icon,
            ToolTipText = "LockScreen Spike",
            Menu = menu,
        };

        // Icône template : le système colore la silhouette selon clair/sombre
        MacOSProperties.SetIsTemplateIcon(tray, true);

        var icons = new TrayIcons { tray };
        TrayIcon.SetIcons(this, icons);

        // Diagnostic spike : l'implémentation native a-t-elle été créée ?
        Console.WriteLine($"[spike] NativeMenuExporter={(tray.NativeMenuExporter != null ? "oui" : "non")}");

        // Fenêtre minimale pour maintenir le processus vivant
        var window = new Window
        {
            Title = "LockScreen Spike Tray",
            Width = 320,
            Height = 180,
            Content = new TextBlock
            {
                Text = "Spike TrayIcon macOS — vérifie la menu bar.",
                Margin = new Thickness(16),
            },
        };
        window.Closed += (_, _) => Environment.Exit(0);
        window.Show();

        base.OnFrameworkInitializationCompleted();
    }
}