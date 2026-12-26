using System.Text.Json;

namespace LockScreen.Core;

/// <summary>Réglages persistés (JSON local utilisateur).</summary>
public sealed record Settings(
    bool Configured,
    IReadOnlyList<KeyId> LockShortcut,
    int MaxDurationMinutes,
    int CameraIndex,
    bool PhotosEnabled,
    bool LaunchAtStartup,
    string CodeHashBase64,
    string CodeSaltBase64,
    IReadOnlyList<KeyId> Combination,
    bool LockOverlayBlackBackground,
    bool LockOverlayShowMessage,
    string LockOverlayMessage,
    string LockOverlayMediaPath);

/// <summary>Lecture/écriture JSON des réglages ; clamp de la durée max (F13).</summary>
public sealed class SettingsStore
{
    private readonly string _path;

    public SettingsStore(string filePath) => _path = filePath;

    public static Settings Defaults() => new(
        Configured: false,
        LockShortcut: [new KeyId(KeyIdMap.Shift), new KeyId(KeyIdMap.Control), new KeyId(KeyIdMap.Alt), KeyIdMap.Letter('L')],
        MaxDurationMinutes: 60,
        CameraIndex: -1,
        PhotosEnabled: true,
        LaunchAtStartup: false,
        CodeHashBase64: "",
        CodeSaltBase64: "",
        Combination: [],
        LockOverlayBlackBackground: false,
        LockOverlayShowMessage: false,
        LockOverlayMessage: "Écran verrouillé",
        LockOverlayMediaPath: "");

    public Settings Load()
    {
        if (!File.Exists(_path))
        {
            return Defaults();
        }

        var loaded = JsonSerializer.Deserialize<Settings>(File.ReadAllText(_path));
        if (loaded is null)
        {
            return Defaults();
        }

        var defaults = Defaults();
        return loaded with
        {
            MaxDurationMinutes = Math.Clamp(loaded.MaxDurationMinutes, 1, 480),
            LockOverlayMessage = loaded.LockOverlayMessage ?? defaults.LockOverlayMessage,
            LockOverlayMediaPath = loaded.LockOverlayMediaPath ?? defaults.LockOverlayMediaPath
        };
    }

    public void Save(Settings s)
    {
        var clamped = s with { MaxDurationMinutes = Math.Clamp(s.MaxDurationMinutes, 1, 480) };
        var directory = Path.GetDirectoryName(Path.GetFullPath(_path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(_path, JsonSerializer.Serialize(clamped));
    }
}
