using LockScreen.Core;
using LockScreen.Platform;

namespace LockScreen.Platform.Tests;

public class PhotoStorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"lockscreen-photos-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    /// <summary>Instant exprimé dans le fuseau local : le nom de fichier porte l'heure locale
    /// quelle que soit la machine de test (BuildFileName utilise ToLocalTime).</summary>
    private static DateTimeOffset LocalTime(int year, int month, int day, int hour, int minute, int second, int millisecond)
    {
        var local = new DateTime(year, month, day, hour, minute, second, millisecond, DateTimeKind.Local);
        return new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
    }

    private SystemPhotoStorage BuildStorage() =>
        new(new PhotoPolicy(TimeProvider.System), name => Path.Combine(_dir, name));

    [Fact]
    public void PhotoStorage_quota_200_deletes_oldest()
    {
        // Review Focus 3 : quota 200 (F19) — la 201e photo supprime la plus ancienne
        var storage = BuildStorage();
        for (var i = 0; i < 201; i++)
        {
            storage.Write([1, 2, 3], LocalTime(2026, 12, 25, 12, 0, 0, i));
        }

        var files = Directory.GetFiles(_dir, "*.jpg");
        Assert.Equal(200, files.Length);
        Assert.DoesNotContain(files, f => Path.GetFileName(f) == "20261225-120000-000.jpg");
        Assert.Contains(files, f => Path.GetFileName(f) == "20261225-120000-200.jpg");
    }

    [Fact]
    public void Write_collision_same_millisecond_gets_suffix()
    {
        var storage = BuildStorage();
        var t = LocalTime(2026, 12, 25, 12, 0, 0, 0);

        storage.Write([1], t);
        var second = storage.Write([2], t);

        Assert.EndsWith("20261225-120000-000-2.jpg", Path.GetFileName(second));
        Assert.Equal(2, Directory.GetFiles(_dir, "*.jpg").Length);
    }

    [Fact]
    public void Write_creates_directory_and_roundtrips_bytes()
    {
        var storage = new SystemPhotoStorage(
            new PhotoPolicy(TimeProvider.System), name => Path.Combine(_dir, "nested", name));

        var path = storage.Write([9, 8, 7], LocalTime(2026, 1, 2, 3, 4, 5, 6));

        Assert.True(File.Exists(path));
        Assert.Equal(new byte[] { 9, 8, 7 }, File.ReadAllBytes(path));
        Assert.Equal("20260102-030405-006.jpg", Path.GetFileName(path));
    }
}