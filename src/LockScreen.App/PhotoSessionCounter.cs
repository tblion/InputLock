namespace LockScreen.App;

/// <summary>
/// Compte les photos d'une session de verrouillage ; remis à zéro à chaque déverrouillage
/// (toast « Déverrouillé (N photos) », F19). Revision plan (i).
/// </summary>
public sealed class PhotoSessionCounter
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public void Increment() => Interlocked.Increment(ref _count);

    public void Reset() => Volatile.Write(ref _count, 0);
}