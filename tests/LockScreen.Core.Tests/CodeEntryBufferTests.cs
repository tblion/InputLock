using LockScreen.Core;

namespace LockScreen.Core.Tests;

public class CodeEntryBufferTests
{
    private static InputEvent Pressed(KeyId k) => new(InputKind.KeyPressed, k, 0);

    [Fact]
    public void Main_row_keys_append_to_buffer()
    {
        var buffer = new CodeEntryBuffer();

        buffer.Feed(Pressed(KeyIdMap.Letter('A')));
        buffer.Feed(Pressed(KeyIdMap.Letter('B')));
        buffer.Feed(Pressed(KeyIdMap.Digit('3')));

        Assert.Equal(
            [KeyIdMap.Letter('A'), KeyIdMap.Letter('B'), KeyIdMap.Digit('3')],
            buffer.Buffer);
    }

    [Fact]
    public void Enter_submits_and_clears()
    {
        var buffer = new CodeEntryBuffer();
        IReadOnlyList<KeyId>? submitted = null;
        buffer.Submitted += code => submitted = code;

        buffer.Feed(Pressed(KeyIdMap.Letter('A')));
        buffer.Feed(Pressed(KeyIdMap.Letter('B')));
        buffer.Feed(Pressed(new KeyId(KeyIdMap.Enter)));

        Assert.NotNull(submitted);
        Assert.Equal([KeyIdMap.Letter('A'), KeyIdMap.Letter('B')], submitted);
        Assert.Empty(buffer.Buffer);
    }

    [Fact]
    public void Enter_with_empty_buffer_does_not_submit()
    {
        var buffer = new CodeEntryBuffer();
        var submitted = 0;
        buffer.Submitted += _ => submitted++;

        buffer.Feed(Pressed(new KeyId(KeyIdMap.Enter)));

        Assert.Equal(0, submitted);
    }

    [Fact]
    public void Escape_clears_and_signals()
    {
        var buffer = new CodeEntryBuffer();
        var cleared = 0;
        buffer.Cleared += () => cleared++;

        buffer.Feed(Pressed(KeyIdMap.Letter('A')));
        buffer.Feed(Pressed(new KeyId(KeyIdMap.Escape)));

        Assert.Equal(1, cleared);
        Assert.Empty(buffer.Buffer);
    }

    [Fact]
    public void Escape_with_empty_buffer_is_silent()
    {
        var buffer = new CodeEntryBuffer();
        var cleared = 0;
        buffer.Cleared += () => cleared++;

        buffer.Feed(Pressed(new KeyId(KeyIdMap.Escape)));

        Assert.Equal(0, cleared);
    }

    [Fact]
    public void Modifiers_and_off_main_row_are_rejected()
    {
        var buffer = new CodeEntryBuffer();
        var rejected = 0;
        buffer.RejectedKey += () => rejected++;

        buffer.Feed(Pressed(new KeyId(KeyIdMap.Shift)));
        buffer.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        buffer.Feed(Pressed(new KeyId(999))); // code hors de l'espace connu

        Assert.Equal(3, rejected);
        Assert.Empty(buffer.Buffer);
    }

    [Fact]
    public void Mouse_events_are_ignored()
    {
        var buffer = new CodeEntryBuffer();
        var rejected = 0;
        buffer.RejectedKey += () => rejected++;

        buffer.Feed(new InputEvent(InputKind.MousePressed, null, 1));
        buffer.Feed(new InputEvent(InputKind.MouseMoved, null, 0));

        Assert.Equal(0, rejected);
        Assert.Empty(buffer.Buffer);
    }

    [Fact]
    public void KeyReleased_does_not_append()
    {
        var buffer = new CodeEntryBuffer();

        buffer.Feed(new InputEvent(InputKind.KeyReleased, KeyIdMap.Letter('A'), 0));

        Assert.Empty(buffer.Buffer);
    }

    [Fact]
    public void Submitted_snapshot_is_independent_of_buffer()
    {
        var buffer = new CodeEntryBuffer();
        IReadOnlyList<KeyId>? submitted = null;
        buffer.Submitted += code => submitted = code;

        buffer.Feed(Pressed(KeyIdMap.Letter('A')));
        buffer.Feed(Pressed(new KeyId(KeyIdMap.Enter)));
        buffer.Feed(Pressed(KeyIdMap.Letter('B'))); // nouveau code après soumission

        Assert.NotNull(submitted);
        Assert.Single(submitted);
        Assert.Equal(KeyIdMap.Letter('A'), submitted[0]);
    }
}