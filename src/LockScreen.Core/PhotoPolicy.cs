using System.Globalization;

namespace LockScreen.Core;

/// <summary>
/// Politique photo : cadence glissante 1 photo / 10 s (F16) et nom de fichier F18/F19.
/// </summary>
public sealed class PhotoPolicy
{
    private static readonly TimeSpan Cadence = TimeSpan.FromSeconds(10);
    private readonly List<DateTimeOffset> _captures = [];

    public PhotoPolicy(TimeProvider time)
    {
        // horloge injectée mais la cadence est décidée par horodatages explicites (tests déterministes)
        _ = time;
    }

    /// <summary>True si une capture est autorisée maintenant (1 toutes les 10 s glissantes).</summary>
    public bool CanCapture(DateTimeOffset now)
    {
        Prune(now);
        return _captures.Count == 0 || now - _captures[^1] >= Cadence;
    }

    public void RecordCapture(DateTimeOffset now)
    {
        Prune(now);
        _captures.Add(now);
    }

    /// <summary>Nom F18/F19 : heure locale, invariant culture.</summary>
    public string BuildFileName(DateTimeOffset now) =>
        now.ToLocalTime().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".jpg";

    private void Prune(DateTimeOffset now)
    {
        _captures.RemoveAll(t => now - t > Cadence);
    }
}