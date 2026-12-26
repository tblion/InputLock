using LockScreen.Core;

namespace LockScreen.Core.Tests;

public class CombinationRecorderTests
{
    private static InputEvent Pressed(KeyId k) => new(InputKind.KeyPressed, k, 0);
    private static InputEvent Released(KeyId k) => new(InputKind.KeyReleased, k, 0);

    [Fact]
    public void Completes_with_two_modifiers_then_key()
    {
        var recorder = new CombinationRecorder();
        IReadOnlyList<KeyId>? result = null;
        recorder.Completed += seq => result = seq;

        recorder.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Alt)));
        recorder.Feed(Pressed(KeyIdMap.Letter('L')));

        Assert.NotNull(result);
        Assert.Equal(
            [new KeyId(KeyIdMap.Control), new KeyId(KeyIdMap.Alt), KeyIdMap.Letter('L')],
            result);
        Assert.True(SecretRules.IsValidCombination(result));
    }

    [Fact]
    public void Completes_with_three_modifiers()
    {
        var recorder = new CombinationRecorder();
        IReadOnlyList<KeyId>? result = null;
        recorder.Completed += seq => result = seq;

        recorder.Feed(Pressed(new KeyId(KeyIdMap.Shift)));
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Alt)));
        recorder.Feed(Pressed(KeyIdMap.Letter('L')));

        Assert.NotNull(result);
        Assert.True(SecretRules.IsValidCombination(result));
    }

    [Fact]
    public void Single_modifier_then_key_is_incomplete()
    {
        var recorder = new CombinationRecorder();
        IReadOnlyList<KeyId>? result = null;
        var incomplete = 0;
        recorder.Completed += seq => result = seq;
        recorder.IncompleteKey += () => incomplete++;

        recorder.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Pressed(KeyIdMap.Letter('L')));

        Assert.Null(result);
        Assert.Equal(1, incomplete);
    }

    [Fact]
    public void Key_without_modifier_is_incomplete()
    {
        var recorder = new CombinationRecorder();
        var incomplete = 0;
        recorder.IncompleteKey += () => incomplete++;

        recorder.Feed(Pressed(KeyIdMap.Letter('L')));

        Assert.Equal(1, incomplete);
    }

    [Fact]
    public void Released_modifier_is_forgotten()
    {
        var recorder = new CombinationRecorder();
        IReadOnlyList<KeyId>? result = null;
        var incomplete = 0;
        recorder.Completed += seq => result = seq;
        recorder.IncompleteKey += () => incomplete++;

        recorder.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Released(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Pressed(KeyIdMap.Letter('L')));

        Assert.Null(result);
        Assert.Equal(1, incomplete);
    }

    [Fact]
    public void Duplicate_modifier_counts_once()
    {
        var recorder = new CombinationRecorder();
        IReadOnlyList<KeyId>? result = null;
        recorder.Completed += seq => result = seq;

        // le hook peut remonter plusieurs KeyPressed pour la même touche tenue (repeat)
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Alt)));
        recorder.Feed(Pressed(KeyIdMap.Letter('L')));

        Assert.NotNull(result);
        Assert.Equal(
            [new KeyId(KeyIdMap.Control), new KeyId(KeyIdMap.Alt), KeyIdMap.Letter('L')],
            result);
    }

    [Fact]
    public void Escape_cancels_and_resets()
    {
        var recorder = new CombinationRecorder();
        var cancelled = 0;
        IReadOnlyList<KeyId>? result = null;
        recorder.Cancelled += () => cancelled++;
        recorder.Completed += seq => result = seq;

        recorder.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Escape)));
        Assert.Equal(1, cancelled);

        // après annulation, un modificateur seul ne doit rien compléter
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Alt)));
        recorder.Feed(Pressed(KeyIdMap.Letter('L')));
        Assert.Null(result);
    }

    [Fact]
    public void Mouse_events_are_ignored()
    {
        var recorder = new CombinationRecorder();
        var incomplete = 0;
        recorder.IncompleteKey += () => incomplete++;

        recorder.Feed(new InputEvent(InputKind.MousePressed, null, 1));
        recorder.Feed(new InputEvent(InputKind.MouseMoved, null, 0));
        recorder.Feed(new InputEvent(InputKind.MouseWheel, null, 0));

        Assert.Equal(0, incomplete);
    }

    [Fact]
    public void Completed_resets_internal_state()
    {
        var recorder = new CombinationRecorder();
        var completions = 0;
        recorder.Completed += _ => completions++;

        recorder.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Alt)));
        recorder.Feed(Pressed(KeyIdMap.Letter('L')));
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Control)));
        recorder.Feed(Pressed(new KeyId(KeyIdMap.Alt)));
        recorder.Feed(Pressed(KeyIdMap.Letter('L')));

        Assert.Equal(2, completions);
    }
}