using LockScreen.Core;
using LockScreen.Core.Tests.Fakes;

namespace LockScreen.Core.Tests;

public class PrimitivesTests
{
    [Fact]
    public void Fakes_implement_interfaces_and_Unblock_is_idempotent()
    {
        IInputBlocker blocker = new FakeInputBlocker();
        ICamera camera = new FakeCamera();
        IPermissionService permissions = new FakePermissionService();

        // Unblock deux fois : idempotent, ne lance jamais
        blocker.Block();
        blocker.Unblock();
        blocker.Unblock();

        Assert.Equal(1, ((FakeInputBlocker)blocker).BlockCount);
        Assert.Equal(2, ((FakeInputBlocker)blocker).UnblockCount);
        Assert.False(((FakeInputBlocker)blocker).IsBlocked);

        Assert.NotNull(camera);
        Assert.NotNull(permissions);
    }

    [Fact]
    public void KeyId_is_value_based()
    {
        Assert.Equal(new KeyId(42), new KeyId(42));
        Assert.NotEqual(new KeyId(42), new KeyId(43));
    }

    [Fact]
    public void KeyIdMap_L_and_5_are_main_row()
    {
        Assert.True(KeyIdMap.IsMainRowLetterOrDigit(KeyIdMap.Letter('L')));
        Assert.True(KeyIdMap.IsMainRowLetterOrDigit(KeyIdMap.Digit('5')));
        Assert.False(KeyIdMap.IsMainRowLetterOrDigit(new KeyId(KeyIdMap.Escape)));
        Assert.False(KeyIdMap.IsMainRowLetterOrDigit(new KeyId(KeyIdMap.Shift)));
    }

    [Fact]
    public void KeyIdMap_IsModifier_true_for_Shift_false_for_L()
    {
        Assert.True(KeyIdMap.IsModifier(new KeyId(KeyIdMap.Shift)));
        Assert.True(KeyIdMap.IsModifier(new KeyId(KeyIdMap.Control)));
        Assert.True(KeyIdMap.IsModifier(new KeyId(KeyIdMap.Alt)));
        Assert.True(KeyIdMap.IsModifier(new KeyId(KeyIdMap.Super)));
        Assert.False(KeyIdMap.IsModifier(KeyIdMap.Letter('L')));
        Assert.False(KeyIdMap.IsModifier(new KeyId(KeyIdMap.Enter)));
    }

    [Fact]
    public void KeyIdMap_Letter_and_Digit_ranges()
    {
        // 'A'..'Z' → 41..66, '0'..'9' → 70..79 (valeurs figées du plan)
        Assert.Equal(41, KeyIdMap.Letter('A').Value);
        Assert.Equal(66, KeyIdMap.Letter('Z').Value);
        Assert.Equal(70, KeyIdMap.Digit('0').Value);
        Assert.Equal(79, KeyIdMap.Digit('9').Value);
    }
}