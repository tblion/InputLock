using LockScreen.Core;

namespace LockScreen.Core.Tests;

public class SecretStoreTests
{
    private static IReadOnlyList<KeyId> Code(string letters) =>
        letters.Select(KeyIdMap.Letter).ToList();

    [Fact]
    public void VerifyCode_true_after_SetCode()
    {
        var store = new SecretStore();
        store.SetCode(Code("ABCD"));
        Assert.True(store.VerifyCode(Code("ABCD")));
    }

    [Fact]
    public void VerifyCode_false_other_code()
    {
        var store = new SecretStore();
        store.SetCode(Code("ABCD"));
        Assert.False(store.VerifyCode(Code("ABCE")));
        Assert.False(store.VerifyCode(Code("ABC")));
    }

    [Fact]
    public void Hash_differs_for_same_code_with_different_salt()
    {
        var a = new SecretStore();
        var b = new SecretStore();
        a.SetCode(Code("ABCD"));
        b.SetCode(Code("ABCD"));
        Assert.NotEqual(a.CodeHashBase64, b.CodeHashBase64);
        Assert.NotEqual(a.CodeSaltBase64, b.CodeSaltBase64);
        Assert.True(a.VerifyCode(Code("ABCD")));
        Assert.True(b.VerifyCode(Code("ABCD")));
    }

    [Fact]
    public void Combination_stored_plaintext_and_verified_in_order()
    {
        var store = new SecretStore();
        var combo = new List<KeyId> { new(KeyIdMap.Shift), new(KeyIdMap.Control), KeyIdMap.Letter('K') };
        store.SetCombination(combo);
        Assert.True(store.VerifyCombination(combo));
        Assert.False(store.VerifyCombination([new KeyId(KeyIdMap.Control), new KeyId(KeyIdMap.Shift), KeyIdMap.Letter('K')]));
    }

    // --- Règles F1 ---

    [Fact]
    public void IsValidCode_rejects_3_chars_and_33_chars_and_off_mainrow()
    {
        Assert.False(SecretRules.IsValidCode(Code("ABC")));
        Assert.True(SecretRules.IsValidCode(Code("ABCD")));
        var tooLong = Enumerable.Range(0, 33).Select(i => KeyIdMap.Letter('A')).ToList();
        Assert.False(SecretRules.IsValidCode(tooLong));
        Assert.False(SecretRules.IsValidCode([new KeyId(68)])); // hors ligne principale
    }

    [Fact]
    public void IsValidCombination_requires_two_modifiers()
    {
        var two = new List<KeyId> { new(KeyIdMap.Shift), new(KeyIdMap.Control), KeyIdMap.Letter('K') };
        Assert.True(SecretRules.IsValidCombination(two));

        var one = new List<KeyId> { new(KeyIdMap.Shift), KeyIdMap.Letter('K') };
        Assert.False(SecretRules.IsValidCombination(one));

        var sameModifierTwice = new List<KeyId> { new(KeyIdMap.Shift), new(KeyIdMap.Shift), KeyIdMap.Letter('K') };
        Assert.False(SecretRules.IsValidCombination(sameModifierTwice));

        var noKey = new List<KeyId> { new(KeyIdMap.Shift), new(KeyIdMap.Control) };
        Assert.False(SecretRules.IsValidCombination(noKey));
    }
}