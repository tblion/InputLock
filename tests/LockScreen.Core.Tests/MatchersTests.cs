using LockScreen.Core;
using LockScreen.Core.Tests.Fakes;

namespace LockScreen.Core.Tests;

public class MatchersTests
{
    // --- UnlockMatcher : code + Entrée ---

    [Fact]
    public void Abandon_elapsed_after_5s()
    {
        var time = new FakeTimeProvider();
        var matcher = new UnlockMatcher(time);
        var fired = 0;
        matcher.AbandonElapsed += () => fired++;

        matcher.Feed(KeyIdMap.Letter('A'));
        time.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal(0, fired);
        time.Advance(TimeSpan.FromSeconds(1.001));
        Assert.Equal(1, fired);
    }

    [Fact]
    public void Escape_with_buffer_raises_EscapeMidEntry()
    {
        var time = new FakeTimeProvider();
        var matcher = new UnlockMatcher(time);
        var fired = 0;
        matcher.EscapeMidEntry += () => fired++;

        matcher.Feed(KeyIdMap.Letter('A'));
        matcher.Feed(new KeyId(KeyIdMap.Escape));

        Assert.Equal(1, fired);
        Assert.Empty(matcher.Buffer);
    }

    [Fact]
    public void Submit_raises_Submitted()
    {
        var time = new FakeTimeProvider();
        var matcher = new UnlockMatcher(time);
        IReadOnlyList<KeyId>? submitted = null;
        matcher.Submitted += buffer => submitted = buffer;

        matcher.Feed(KeyIdMap.Letter('A'));
        matcher.Feed(KeyIdMap.Digit('5'));
        matcher.Submit();

        Assert.NotNull(submitted);
        Assert.Equal(new[] { KeyIdMap.Letter('A'), KeyIdMap.Digit('5') }, submitted);
        Assert.Empty(matcher.Buffer);
    }

    [Fact]
    public void Feed_ignores_off_mainrow_keys()
    {
        // Review Focus 2 : dead keys / touches hors ligne principale ignorées, sans événement parasite
        var time = new FakeTimeProvider();
        var matcher = new UnlockMatcher(time);
        var escapeFired = 0;
        var abandonFired = 0;
        matcher.EscapeMidEntry += () => escapeFired++;
        matcher.AbandonElapsed += () => abandonFired++;

        matcher.Feed(new KeyId(99));            // hors plage
        matcher.Feed(new KeyId(68));            // zone libre hors ligne principale (entre Z et 0)
        matcher.Feed(new KeyId(KeyIdMap.Shift));  // modificateur : jamais dans le buffer du code

        Assert.Empty(matcher.Buffer);
        Assert.Equal(0, escapeFired);
        Assert.Equal(0, abandonFired);

        time.Advance(TimeSpan.FromSeconds(6));
        Assert.Equal(0, abandonFired); // rien saisi → pas d'abandon
    }

    [Fact]
    public void Feed_restarts_abandon_timer()
    {
        var time = new FakeTimeProvider();
        var matcher = new UnlockMatcher(time);
        var fired = 0;
        matcher.AbandonElapsed += () => fired++;

        matcher.Feed(KeyIdMap.Letter('A'));
        time.Advance(TimeSpan.FromSeconds(4));
        matcher.Feed(KeyIdMap.Letter('B')); // relance le timer
        time.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal(0, fired);
        time.Advance(TimeSpan.FromSeconds(1.001));
        Assert.Equal(1, fired);
    }

    // --- CombinationMatcher : ≥2 modificateurs + touche, sans Entrée ---

    [Fact]
    public void Combination_Matched_with_two_modifiers_and_key()
    {
        var matcher = new CombinationMatcher();
        var fired = 0;
        matcher.Matched += () => fired++;
        matcher.SetExpected([new KeyId(KeyIdMap.Shift), new KeyId(KeyIdMap.Control), KeyIdMap.Letter('K')]);

        matcher.OnKeyPressed(new KeyId(KeyIdMap.Shift));
        matcher.OnKeyPressed(new KeyId(KeyIdMap.Control));
        matcher.OnKeyPressed(KeyIdMap.Letter('K'));

        Assert.Equal(1, fired);
    }

    [Fact]
    public void Combination_not_matched_with_one_modifier()
    {
        var matcher = new CombinationMatcher();
        var fired = 0;
        matcher.Matched += () => fired++;
        matcher.SetExpected([new KeyId(KeyIdMap.Shift), new KeyId(KeyIdMap.Control), KeyIdMap.Letter('K')]);

        matcher.OnKeyPressed(new KeyId(KeyIdMap.Shift));
        matcher.OnKeyPressed(KeyIdMap.Letter('K'));

        Assert.Equal(0, fired);
    }

    // --- ShortcutMatcher : même mécanique pour le raccourci global ---

    [Fact]
    public void Shortcut_Hit_on_Ctrl_Alt_Shift_L()
    {
        var matcher = new ShortcutMatcher();
        var fired = 0;
        matcher.Hit += () => fired++;
        matcher.SetExpected([
            new KeyId(KeyIdMap.Control),
            new KeyId(KeyIdMap.Alt),
            new KeyId(KeyIdMap.Shift),
            KeyIdMap.Letter('L'),
        ]);

        matcher.OnKeyPressed(new KeyId(KeyIdMap.Control));
        matcher.OnKeyPressed(new KeyId(KeyIdMap.Alt));
        matcher.OnKeyPressed(new KeyId(KeyIdMap.Shift));
        matcher.OnKeyPressed(KeyIdMap.Letter('L'));

        Assert.Equal(1, fired);
    }

    [Fact]
    public void Shortcut_no_hit_when_modifier_released_early()
    {
        var matcher = new ShortcutMatcher();
        var fired = 0;
        matcher.Hit += () => fired++;
        matcher.SetExpected([
            new KeyId(KeyIdMap.Control),
            new KeyId(KeyIdMap.Alt),
            new KeyId(KeyIdMap.Shift),
            KeyIdMap.Letter('L'),
        ]);

        matcher.OnKeyPressed(new KeyId(KeyIdMap.Control));
        matcher.OnKeyPressed(new KeyId(KeyIdMap.Alt));
        matcher.OnKeyReleased(new KeyId(KeyIdMap.Control)); // relâché trop tôt
        matcher.OnKeyPressed(new KeyId(KeyIdMap.Shift));
        matcher.OnKeyPressed(KeyIdMap.Letter('L'));

        Assert.Equal(0, fired);
    }
}