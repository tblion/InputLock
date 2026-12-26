using LockScreen.Core;

namespace LockScreen.Core.Tests;

public class SettingsStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"lockscreen-settings-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    [Fact]
    public void Load_missing_file_returns_defaults()
    {
        var store = new SettingsStore(_path);
        var s = store.Load();

        Assert.False(s.Configured);
        Assert.Equal(60, s.MaxDurationMinutes);
        Assert.Equal(-1, s.CameraIndex);
        Assert.True(s.PhotosEnabled);
        Assert.False(s.LaunchAtStartup);
        // raccourci par défaut : Shift+Ctrl+Alt+L (ordre du plan)
        Assert.Equal(
            [new KeyId(KeyIdMap.Shift), new KeyId(KeyIdMap.Control), new KeyId(KeyIdMap.Alt), KeyIdMap.Letter('L')],
            s.LockShortcut);
        Assert.Empty(s.Combination);
        Assert.Equal("", s.CodeHashBase64);
        Assert.Equal("", s.CodeSaltBase64);
        Assert.False(s.LockOverlayBlackBackground);
        Assert.False(s.LockOverlayShowMessage);
        Assert.Equal("Écran verrouillé", s.LockOverlayMessage);
        Assert.Equal("", s.LockOverlayMediaPath);
    }

    [Fact]
    public void SettingsStore_roundtrip_json()
    {
        var store = new SettingsStore(_path);
        var original = new Settings(
            Configured: true,
            LockShortcut: [new KeyId(KeyIdMap.Control), new KeyId(KeyIdMap.Alt), new KeyId(KeyIdMap.Shift), KeyIdMap.Letter('K')],
            MaxDurationMinutes: 90,
            CameraIndex: 2,
            PhotosEnabled: false,
            LaunchAtStartup: true,
            CodeHashBase64: "hash",
            CodeSaltBase64: "salt",
            Combination: [new KeyId(KeyIdMap.Shift), new KeyId(KeyIdMap.Control), KeyIdMap.Letter('Z')],
            LockOverlayBlackBackground: true,
            LockOverlayShowMessage: false,
            LockOverlayMessage: "Accès suspendu",
            LockOverlayMediaPath: "C:\\Media\\park.gif");

        store.Save(original);
        var loaded = store.Load();

        // enregistrements avec listes : comparaison champ par champ (égalité de référence des listes)
        Assert.Equal(original.Configured, loaded.Configured);
        Assert.Equal(original.LockShortcut, loaded.LockShortcut);
        Assert.Equal(original.MaxDurationMinutes, loaded.MaxDurationMinutes);
        Assert.Equal(original.CameraIndex, loaded.CameraIndex);
        Assert.Equal(original.PhotosEnabled, loaded.PhotosEnabled);
        Assert.Equal(original.LaunchAtStartup, loaded.LaunchAtStartup);
        Assert.Equal(original.CodeHashBase64, loaded.CodeHashBase64);
        Assert.Equal(original.CodeSaltBase64, loaded.CodeSaltBase64);
        Assert.Equal(original.Combination, loaded.Combination);
        Assert.Equal(original.LockOverlayBlackBackground, loaded.LockOverlayBlackBackground);
        Assert.Equal(original.LockOverlayShowMessage, loaded.LockOverlayShowMessage);
        Assert.Equal(original.LockOverlayMessage, loaded.LockOverlayMessage);
        Assert.Equal(original.LockOverlayMediaPath, loaded.LockOverlayMediaPath);
    }

    [Fact]
    public void SettingsStore_missing_overlay_properties_uses_defaults()
    {
        File.WriteAllText(
            _path,
            """{"Configured":false,"LockShortcut":[],"MaxDurationMinutes":60,"CameraIndex":-1,"PhotosEnabled":true,"LaunchAtStartup":false,"CodeHashBase64":"","CodeSaltBase64":"","Combination":[]}""");

        var settings = new SettingsStore(_path).Load();

        Assert.False(settings.LockOverlayBlackBackground);
        Assert.False(settings.LockOverlayShowMessage);
        Assert.Equal("Écran verrouillé", settings.LockOverlayMessage);
        Assert.Equal("", settings.LockOverlayMediaPath);
    }

    [Fact]
    public void SettingsStore_explicit_overlay_values_are_preserved()
    {
        File.WriteAllText(
            _path,
            """{"Configured":false,"LockShortcut":[],"MaxDurationMinutes":60,"CameraIndex":-1,"PhotosEnabled":true,"LaunchAtStartup":false,"CodeHashBase64":"","CodeSaltBase64":"","Combination":[],"LockOverlayBlackBackground":true,"LockOverlayShowMessage":false,"LockOverlayMessage":"","LockOverlayMediaPath":"C:\\Media\\park.gif"}""");

        var settings = new SettingsStore(_path).Load();

        Assert.True(settings.LockOverlayBlackBackground);
        Assert.False(settings.LockOverlayShowMessage);
        Assert.Equal("", settings.LockOverlayMessage);
        Assert.Equal("C:\\Media\\park.gif", settings.LockOverlayMediaPath);
    }

    [Fact]
    public void Save_creates_missing_parent_directory()
    {
        var root = Path.Combine(Path.GetTempPath(), $"lockscreen-settings-{Guid.NewGuid():N}");
        var store = new SettingsStore(Path.Combine(root, "nested", "settings.json"));

        try
        {
            store.Save(SettingsStore.Defaults());

            Assert.True(File.Exists(Path.Combine(root, "nested", "settings.json")));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void MaxDuration_clamped_to_1_and_480()
    {
        var store = new SettingsStore(_path);
        var s = store.Load();

        store.Save(s with { MaxDurationMinutes = 0 });
        Assert.Equal(1, store.Load().MaxDurationMinutes);

        store.Save(s with { MaxDurationMinutes = 1000 });
        Assert.Equal(480, store.Load().MaxDurationMinutes);
    }

    [Fact]
    public void KeyId_serialized_as_value_object()
    {
        var store = new SettingsStore(_path);
        store.Save(store.Load() with { Combination = [KeyIdMap.Letter('A')] });
        var json = File.ReadAllText(_path);
        Assert.Contains("\"Value\":41", json);
    }
}
