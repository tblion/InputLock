using System.Security.Cryptography;

namespace LockScreen.Core;

/// <summary>
/// Secrets de déverrouillage : code en PBKDF2-SHA256 + salt (jamais en clair),
/// combinaison en clair (formulation de la spec d'origine).
/// </summary>
public sealed class SecretStore
{
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int Iterations = 100_000;

    private byte[] _codeHash = [];
    private byte[] _codeSalt = [];
    private KeyId[] _combination = [];

    public string CodeHashBase64 => Convert.ToBase64String(_codeHash);

    public string CodeSaltBase64 => Convert.ToBase64String(_codeSalt);

    public void SetCode(IReadOnlyList<KeyId> code)
    {
        _codeSalt = RandomNumberGenerator.GetBytes(SaltSize);
        _codeHash = Derive(code, _codeSalt);
    }

    /// <summary>Re-dérive et compare en temps constant.</summary>
    public bool VerifyCode(IReadOnlyList<KeyId> code)
    {
        if (_codeHash.Length == 0 || _codeSalt.Length == 0)
        {
            return false;
        }

        var candidate = Derive(code, _codeSalt);
        return CryptographicOperations.FixedTimeEquals(candidate, _codeHash);
    }

    /// <summary>La combinaison reste en clair (spec).</summary>
    public void SetCombination(IReadOnlyList<KeyId> seq) => _combination = seq.ToArray();

    /// <summary>Combinaison courante (vide si non définie).</summary>
    public IReadOnlyList<KeyId> Combination => _combination;

    public bool VerifyCombination(IReadOnlyList<KeyId> seq) => _combination.SequenceEqual(seq);

    /// <summary>Recharge les secrets persistés (Settings) sans ré-hacher le code.</summary>
    public void Restore(string codeHashBase64, string codeSaltBase64, IReadOnlyList<KeyId> combination)
    {
        _codeHash = codeHashBase64.Length == 0 ? [] : Convert.FromBase64String(codeHashBase64);
        _codeSalt = codeSaltBase64.Length == 0 ? [] : Convert.FromBase64String(codeSaltBase64);
        _combination = combination.ToArray();
    }

    private static byte[] Derive(IReadOnlyList<KeyId> code, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(ToBytes(code), salt, Iterations, HashAlgorithmName.SHA256, KeySize);

    private static byte[] ToBytes(IReadOnlyList<KeyId> code)
    {
        var bytes = new byte[code.Count * 4];
        for (var i = 0; i < code.Count; i++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 4), code[i].Value);
        }

        return bytes;
    }
}