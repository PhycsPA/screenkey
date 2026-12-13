using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace ScreenKey.Windows.Core.Code;

public sealed class CodeAuthority
{
    private readonly RelayClient _relay;

    public CodeAuthority(RelayClient relay) => _relay = relay;

    public string GenerateCode(int byteLength = 16)
    {
        var bytes = RandomNumberGenerator.GetBytes(byteLength);
        return Convert.ToHexString(bytes);
    }

    public (string HashBase64, string SaltBase64) HashCode(string code)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Hash(code, salt);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    public bool Verify(string code, string hashBase64, string saltBase64)
    {
        var salt = Convert.FromBase64String(saltBase64);
        var expected = Convert.FromBase64String(hashBase64);
        var actual = Hash(code, salt);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>
    /// Generate → hash → deliver via relay → zeroize. Never returns plaintext to callers after success.
    /// </summary>
    public async Task<(bool Ok, string? Error, string? HashBase64, string? SaltBase64)> CreateAndDeliverBlindAsync(
        string keyholderDiscordId,
        CancellationToken cancellationToken = default)
    {
        var code = GenerateCode();
        try
        {
            var (hash, salt) = HashCode(code);
            var deliver = await _relay.DeliverAsync(keyholderDiscordId, code, cancellationToken).ConfigureAwait(false);
            if (!deliver.Ok)
                return (false, deliver.Error ?? "Delivery failed", null, null);
            return (true, null, hash, salt);
        }
        finally
        {
            // Best-effort zeroize of string is limited in .NET; overwrite local if we used a buffer.
            code = new string('\0', code.Length);
        }
    }

    private static byte[] Hash(string code, byte[] salt)
    {
        var argon = new Argon2id(Encoding.UTF8.GetBytes(code))
        {
            Salt = salt,
            DegreeOfParallelism = 2,
            MemorySize = 32 * 1024,
            Iterations = 3
        };
        return argon.GetBytes(32);
    }
}
