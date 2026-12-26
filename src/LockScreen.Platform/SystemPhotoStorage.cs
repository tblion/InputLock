using LockScreen.Core;
namespace LockScreen.Platform;

/// <summary>
/// Stockage photo local (F18–F19) : dossier utilisateur LockScreen/Photos, quota 200 photos
/// (la plus ancienne supprimée), noms via <see cref="PhotoPolicy"/> (heure locale, invariant),
/// collision même milliseconde : suffixe -2, -3… avant l'extension.
/// La racine est injectable (Func nom → chemin absolu) pour rendre le quota testable.
/// </summary>
public sealed class SystemPhotoStorage
{
    public const int MaxPhotos = 200;

    private readonly PhotoPolicy _policy;
    private readonly Func<string, string> _resolvePath;

    public SystemPhotoStorage(PhotoPolicy policy, Func<string, string>? pathResolver = null)
    {
        _policy = policy;
        _resolvePath = pathResolver ?? (name => Path.Combine(DefaultRoot, name));
    }

    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LockScreen",
        "Photos");

    /// <summary>Écrit la photo et applique le quota ; retourne le chemin final.</summary>
    public string Write(byte[] jpeg, DateTimeOffset when)
    {
        var name = _policy.BuildFileName(when);
        var full = _resolvePath(UniqueName(name));
        var directory = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(full, jpeg);
        EnforceQuota(directory);
        return full;
    }

    private string UniqueName(string name)
    {
        var candidate = name;
        var suffix = 2;
        while (File.Exists(_resolvePath(candidate)))
        {
            candidate = $"{Path.GetFileNameWithoutExtension(name)}-{suffix}{Path.GetExtension(name)}";
            suffix++;
        }

        return candidate;
    }

    private static void EnforceQuota(string directory)
    {
        // tri par nom : l'horodatage F18 est chronologique et déterministe (suffixes de
        // collision same-ms regroupés sans impact) ; la plus ancienne part en premier
        var files = Directory.GetFiles(directory, "*.jpg")
            .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal)
            .ToArray();

        for (var i = 0; i < files.Length - MaxPhotos; i++)
        {
            File.Delete(files[i]);
        }
    }
}