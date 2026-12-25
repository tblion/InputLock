using System.Globalization;
using LockScreen.Core;
using LockScreen.Core.Tests.Fakes;

namespace LockScreen.Core.Tests;

public class PhotoPolicyTests
{
    [Fact]
    public void CanCapture_true_first()
    {
        var policy = new PhotoPolicy(new FakeTimeProvider());
        Assert.True(policy.CanCapture(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void CanCapture_false_within_10s()
    {
        var policy = new PhotoPolicy(new FakeTimeProvider());
        var t0 = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
        policy.RecordCapture(t0);
        Assert.False(policy.CanCapture(t0.AddSeconds(9)));
    }

    [Fact]
    public void CanCapture_true_after_10s()
    {
        var policy = new PhotoPolicy(new FakeTimeProvider());
        var t0 = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
        policy.RecordCapture(t0);
        Assert.True(policy.CanCapture(t0.AddSeconds(10)));
    }

    [Fact]
    public void BuildFileName_format_local_time()
    {
        var policy = new PhotoPolicy(new FakeTimeProvider());
        // instant exprimé dans le fuseau local : le nom doit porter l'heure locale littérale
        var localOffset = TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 25, 13, 14, 15, DateTimeKind.Local));
        var now = new DateTimeOffset(2026, 12, 25, 13, 14, 15, 123, localOffset);

        var name = policy.BuildFileName(now);

        Assert.Equal("20261225-131415-123.jpg", name);
        Assert.Matches(@"^\d{8}-\d{6}-\d{3}\.jpg$", name);
    }

    [Fact]
    public void BuildFileName_uses_invariant_format()
    {
        var policy = new PhotoPolicy(new FakeTimeProvider());
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, 6, TimeSpan.Zero);
        var name = policy.BuildFileName(now);
        Assert.Equal(now.ToLocalTime().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".jpg", name);
    }
}