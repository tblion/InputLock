using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Labs.Gif;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using LockScreen.Core;

namespace LockScreen.App;

internal sealed record OverlayScreen(string Id, PixelPoint Position, PixelSize Size, double Scaling);

internal interface ILockOverlayWindow
{
    void Show();
    void Close();
}

internal interface ILockOverlayWindowFactory
{
    ILockOverlayWindow Create(OverlayScreen screen, Settings settings);
}

/// <summary>Réconcilie les voiles UI avec un snapshot versionné de l’état et des réglages.</summary>
internal sealed class LockScreenOverlayService
{
    private readonly Func<IReadOnlyList<OverlayScreen>> _getScreens;
    private readonly ILockOverlayWindowFactory _windowFactory;
    private readonly AvaloniaOverlayScreenProvider? _screenProvider;
    private readonly Dictionary<string, ILockOverlayWindow> _windows = [];
    private long _latestVersion = -1;
    private OverlayContent? _currentContent;

    public LockScreenOverlayService()
    {
        _screenProvider = new AvaloniaOverlayScreenProvider();
        _getScreens = _screenProvider.GetConnectedScreens;
        _windowFactory = new AvaloniaLockOverlayWindowFactory();
    }

    internal LockScreenOverlayService(
        Func<IReadOnlyList<OverlayScreen>> getScreens,
        ILockOverlayWindowFactory windowFactory)
    {
        _getScreens = getScreens;
        _windowFactory = windowFactory;
    }

    public void Update(long version, LockState state, Settings settings)
    {
        if (version <= _latestVersion)
        {
            return;
        }

        _latestVersion = version;
        var content = new OverlayContent(
            settings.LockOverlayBlackBackground,
            settings.LockOverlayShowMessage,
            settings.LockOverlayMessage,
            settings.LockOverlayMediaPath);

        if (state != LockState.Blocked || !content.HasVisibleContent)
        {
            CloseAll();
            return;
        }

        var screens = _getScreens();
        if (screens.Count == 0)
        {
            CloseAll();
            return;
        }

        if (_currentContent is not null && _currentContent != content)
        {
            CloseAll();
        }

        _currentContent = content;
        var activeIds = screens.Select(screen => screen.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var removedId in _windows.Keys.Where(id => !activeIds.Contains(id)).ToArray())
        {
            CloseWindow(removedId);
        }

        foreach (var screen in screens)
        {
            if (_windows.ContainsKey(screen.Id))
            {
                continue;
            }

            try
            {
                var window = _windowFactory.Create(screen, settings);
                _windows.Add(screen.Id, window);
                window.Show();
            }
            catch (Exception)
            {
                CloseWindow(screen.Id);
                // Une fenêtre indisponible ne doit pas empêcher les autres écrans d’être couverts.
            }
        }
    }

    public void CloseAll()
    {
        foreach (var id in _windows.Keys.ToArray())
        {
            CloseWindow(id);
        }

        _currentContent = null;
    }

    public void CloseAll(long version)
    {
        if (version < _latestVersion)
        {
            return;
        }

        _latestVersion = version;
        CloseAll();
        try
        {
            _screenProvider?.Close();
        }
        catch (Exception)
        {
            // L’arrêt du processus éliminera aussi l’ancre si Avalonia ne peut plus la fermer.
        }
    }

    private void CloseWindow(string id)
    {
        if (!_windows.Remove(id, out var window))
        {
            return;
        }

        try
        {
            window.Close();
        }
        catch (Exception)
        {
            // Une fermeture de voile ratée ne doit pas retarder la libération du hook.
        }
    }

    private sealed record OverlayContent(
        bool BlackBackground,
        bool ShowMessage,
        string Message,
        string MediaPath)
    {
        public bool HasVisibleContent =>
            BlackBackground || (ShowMessage && !string.IsNullOrWhiteSpace(Message)) ||
            (!string.IsNullOrWhiteSpace(MediaPath) && File.Exists(MediaPath));
    }
}

internal sealed class AvaloniaOverlayScreenProvider
{
    private Window? _anchor;

    public IReadOnlyList<OverlayScreen> GetConnectedScreens()
    {
        if (_anchor is null)
        {
            _anchor = new Window
            {
                Width = 1,
                Height = 1,
                Opacity = 0,
                ShowInTaskbar = false,
                Topmost = false,
                ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                WindowDecorations = global::Avalonia.Controls.WindowDecorations.None,
                TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            };
            _anchor.Show();
        }

        return _anchor.Screens?.All
            .Select(screen => new OverlayScreen(
                $"{screen.Bounds.X}:{screen.Bounds.Y}:{screen.Bounds.Width}:{screen.Bounds.Height}:{screen.Scaling}",
                screen.Bounds.TopLeft,
                screen.Bounds.Size,
                screen.Scaling))
            .ToArray() ?? [];
    }

    public void Close()
    {
        if (_anchor is { } anchor)
        {
            _anchor = null;
            anchor.Close();
        }
    }
}

internal sealed class AvaloniaLockOverlayWindowFactory : ILockOverlayWindowFactory
{
    public ILockOverlayWindow Create(OverlayScreen screen, Settings settings) =>
        new AvaloniaLockOverlayWindow(screen, settings);
}

internal sealed class AvaloniaLockOverlayWindow : Window, ILockOverlayWindow
{
    private IDisposable? _mediaResource;

    public AvaloniaLockOverlayWindow(OverlayScreen screen, Settings settings)
    {
        Position = screen.Position;
        Width = screen.Size.Width / screen.Scaling;
        Height = screen.Size.Height / screen.Scaling;
        WindowStartupLocation = WindowStartupLocation.Manual;
        WindowDecorations = global::Avalonia.Controls.WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        Background = settings.LockOverlayBlackBackground ? Brushes.Black : Brushes.Transparent;
        TransparencyLevelHint = settings.LockOverlayBlackBackground
            ? [WindowTransparencyLevel.None]
            : [WindowTransparencyLevel.Transparent];
        Content = CreateContent(settings);
        Closed += (_, _) => DisposeMedia();
    }

    private Control CreateContent(Settings settings)
    {
        var content = new Grid();

        if (!string.IsNullOrWhiteSpace(settings.LockOverlayMediaPath))
        {
            try
            {
                var mediaPath = settings.LockOverlayMediaPath;
                if (string.Equals(Path.GetExtension(mediaPath), ".gif", StringComparison.OrdinalIgnoreCase))
                {
                    var stream = File.OpenRead(mediaPath);
                    try
                    {
                        var gifSource = GifStreamSource.FromStream(stream);
                        _mediaResource = gifSource;
                        content.Children.Add(new GifImage
                        {
                            Source = gifSource,
                            Stretch = Stretch.Uniform,
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            VerticalAlignment = VerticalAlignment.Stretch,
                        });
                    }
                    catch
                    {
                        stream.Dispose();
                        throw;
                    }
                }
                else
                {
                    var bitmap = new Bitmap(mediaPath);
                    _mediaResource = bitmap;
                    content.Children.Add(new Image
                    {
                        Source = bitmap,
                        Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch,
                    });
                }
            }
            catch (Exception)
            {
                // Média illisible : fond et message restent disponibles.
            }
        }

        if (settings.LockOverlayShowMessage && !string.IsNullOrWhiteSpace(settings.LockOverlayMessage))
        {
            content.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(180, 0, 0, 0)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(24, 16),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = Math.Max(240, Width - 48),
                Child = new TextBlock
                {
                    Text = settings.LockOverlayMessage,
                    Foreground = Brushes.White,
                    FontSize = 36,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                },
            });
        }

        return content;
    }

    private void DisposeMedia()
    {
        _mediaResource?.Dispose();
        _mediaResource = null;
    }
}
