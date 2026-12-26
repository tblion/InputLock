using Avalonia;
using LockScreen.App;
using LockScreen.Core;

namespace LockScreen.App.Tests;

public sealed class LockScreenOverlayServiceTests
{
    [Fact]
    public void Update_with_no_visible_content_creates_no_windows()
    {
        var fixture = new Fixture();

        fixture.Service.Update(1, LockState.Blocked, SettingsStore.Defaults());

        Assert.Empty(fixture.Factory.Windows);
    }

    [Fact]
    public void Update_shows_one_window_per_connected_screen_and_reuses_them()
    {
        var fixture = new Fixture(
            Screen("primary", 0, 0),
            Screen("secondary", 1920, 0));
        var settings = SettingsStore.Defaults() with { LockOverlayBlackBackground = true };

        fixture.Service.Update(1, LockState.Blocked, settings);
        fixture.Service.Update(2, LockState.Blocked, settings);

        Assert.Equal(2, fixture.Factory.Windows.Count);
        Assert.All(fixture.Factory.Windows, window => Assert.Equal(1, window.ShowCount));
    }

    [Fact]
    public void Update_shows_message_without_black_background()
    {
        var fixture = new Fixture(Screen("primary", 0, 0));
        var settings = SettingsStore.Defaults() with { LockOverlayShowMessage = true };

        fixture.Service.Update(1, LockState.Blocked, settings);

        Assert.Single(fixture.Factory.Windows);
    }

    [Fact]
    public void Update_shows_media_without_black_background_or_message()
    {
        var fixture = new Fixture(Screen("primary", 0, 0));
        var path = Path.GetTempFileName();

        try
        {
            fixture.Service.Update(
                1,
                LockState.Blocked,
                SettingsStore.Defaults() with { LockOverlayMediaPath = path });

            Assert.Single(fixture.Factory.Windows);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Update_combines_black_background_message_and_media()
    {
        var fixture = new Fixture(Screen("primary", 0, 0));
        var path = Path.GetTempFileName();

        try
        {
            fixture.Service.Update(
                1,
                LockState.Blocked,
                SettingsStore.Defaults() with
                {
                    LockOverlayBlackBackground = true,
                    LockOverlayShowMessage = true,
                    LockOverlayMessage = "Test",
                    LockOverlayMediaPath = path,
                });

            Assert.Single(fixture.Factory.Windows);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Update_reconciles_screens_added_and_removed_between_cycles()
    {
        var fixture = new Fixture(Screen("primary", 0, 0));
        var settings = SettingsStore.Defaults() with { LockOverlayBlackBackground = true };
        fixture.Service.Update(1, LockState.Blocked, settings);
        var firstWindow = fixture.Factory.Windows.Single();

        fixture.Screens.Add(Screen("secondary", 1920, 0));
        fixture.Service.Update(2, LockState.Blocked, settings);
        Assert.Equal(2, fixture.Factory.Windows.Count);

        fixture.Screens.RemoveAll(screen => screen.Id == "primary");
        fixture.Service.Update(3, LockState.Blocked, settings);

        Assert.Equal(1, firstWindow.CloseCount);
        Assert.Equal(2, fixture.Factory.Windows.Count);
    }

    [Fact]
    public void Update_continues_when_one_screen_window_cannot_be_created()
    {
        var fixture = new Fixture(
            Screen("primary", 0, 0),
            Screen("secondary", 1920, 0));
        fixture.Factory.FailOnScreenId = "primary";

        fixture.Service.Update(
            1,
            LockState.Blocked,
            SettingsStore.Defaults() with { LockOverlayBlackBackground = true });

        Assert.Single(fixture.Factory.Windows);
        Assert.Equal(1, fixture.Factory.Windows[0].ShowCount);
    }

    [Fact]
    public void Update_closes_all_windows_after_leaving_blocked()
    {
        var fixture = new Fixture(Screen("primary", 0, 0));
        var settings = SettingsStore.Defaults() with { LockOverlayShowMessage = true };
        fixture.Service.Update(1, LockState.Blocked, settings);
        var window = fixture.Factory.Windows.Single();

        fixture.Service.Update(2, LockState.Free, settings);

        Assert.Equal(1, window.CloseCount);
    }

    [Fact]
    public void Update_ignores_outdated_blocked_snapshot_after_newer_unblocked_snapshot()
    {
        var fixture = new Fixture(Screen("primary", 0, 0));
        var settings = SettingsStore.Defaults() with { LockOverlayBlackBackground = true };

        fixture.Service.Update(2, LockState.Free, settings);
        fixture.Service.Update(1, LockState.Blocked, settings);

        Assert.Empty(fixture.Factory.Windows);
    }

    [Fact]
    public void CloseAll_version_prevents_older_queued_update_from_reopening()
    {
        var fixture = new Fixture(Screen("primary", 0, 0));
        var settings = SettingsStore.Defaults() with { LockOverlayBlackBackground = true };

        fixture.Service.CloseAll(3);
        fixture.Service.Update(2, LockState.Blocked, settings);

        Assert.Empty(fixture.Factory.Windows);
    }

    [Fact]
    public void Update_does_not_show_missing_media_without_other_content()
    {
        var fixture = new Fixture(Screen("primary", 0, 0));
        var settings = SettingsStore.Defaults() with { LockOverlayMediaPath = Path.Combine(Path.GetTempPath(), "absent.gif") };

        fixture.Service.Update(1, LockState.Blocked, settings);

        Assert.Empty(fixture.Factory.Windows);
    }

    private static OverlayScreen Screen(string id, int x, int y) =>
        new(id, new PixelPoint(x, y), new PixelSize(1920, 1080), 1);

    private sealed class Fixture
    {
        public List<OverlayScreen> Screens { get; }
        public FakeFactory Factory { get; } = new();
        public LockScreenOverlayService Service { get; }

        public Fixture(params OverlayScreen[] screens)
        {
            Screens = [.. screens];
            Service = new LockScreenOverlayService(() => Screens, Factory);
        }
    }

    private sealed class FakeFactory : ILockOverlayWindowFactory
    {
        public List<FakeWindow> Windows { get; } = [];
        public string? FailOnScreenId { get; set; }

        public ILockOverlayWindow Create(OverlayScreen screen, Settings settings)
        {
            if (screen.Id == FailOnScreenId)
            {
                throw new InvalidOperationException("Écran de test indisponible.");
            }

            var window = new FakeWindow();
            Windows.Add(window);
            return window;
        }
    }

    private sealed class FakeWindow : ILockOverlayWindow
    {
        public int ShowCount { get; private set; }
        public int CloseCount { get; private set; }
        public void Show() => ShowCount++;
        public void Close() => CloseCount++;
    }
}
