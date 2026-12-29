using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ITIExamSystem.Core.Helpers;

public static class PasswordSecurity
{
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 128;
    public const int BcryptWorkFactor = 12;

    private const string LegacyPbkdf2Prefix = "PBKDF2$";
    private const string VersionedPbkdf2Prefix = "PBKDF2$v2$";
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int LegacyIterations = 100_000;

    // Precomputed static BCrypt-12 hash used for constant-time dummy verification on unknown emails
    private static readonly string DummyBcryptHash =
        BCrypt.Net.BCrypt.HashPassword("ITI_Dummy_ConstantTime_Guard_2026!", BcryptWorkFactor);

    public static bool ValidateNewPassword(string? password, out string error)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            error = "Password is required.";
            return false;
        }

        if (password.Length < MinPasswordLength || password.Length > MaxPasswordLength)
        {
            error = $"Password must be between {MinPasswordLength} and {MaxPasswordLength} characters.";
            return false;
        }

        error = "";
        return true;
    }

    /// <summary>
    /// Generates a self-describing BCrypt (cost 12) hash compatible with the shared 640-account database.
    /// </summary>
    public static string HashPassword(string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        if (password.Length > MaxPasswordLength)
            throw new ArgumentOutOfRangeException(nameof(password), $"Password cannot exceed {MaxPasswordLength} characters.");

        return BCrypt.Net.BCrypt.HashPassword(password, BcryptWorkFactor);
    }

    public static string? ComputeSessionStamp(string? passwordHash) =>
        string.IsNullOrEmpty(passwordHash)
            ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)))[..32];

    public static void DummyVerify(string? password)
    {
        string candidate = string.IsNullOrEmpty(password)
            ? "empty"
            : (password.Length > MaxPasswordLength ? password[..MaxPasswordLength] : password);
        _ = BCrypt.Net.BCrypt.Verify(candidate, DummyBcryptHash);
    }

    public static bool NeedsRehash(string? storedHash)
    {
        if (string.IsNullOrWhiteSpace(storedHash))
            return false;

        if (IsBcryptPrefix(storedHash) && storedHash.Length == 60)
        {
            try
            {
                return BCrypt.Net.BCrypt.PasswordNeedsRehash(storedHash, BcryptWorkFactor);
            }
            catch (Exception ex) when (ex is BCrypt.Net.SaltParseException or ArgumentException)
            {
                return false;
            }
        }

        // Legacy PBKDF2 or SHA-256 hashes should be transparently upgraded to BCrypt-12 upon login
        return true;
    }

    public static bool VerifyPassword(string password, string storedHash)
    {
        if (string.IsNullOrWhiteSpace(password) ||
            password.Length > MaxPasswordLength ||
            string.IsNullOrWhiteSpace(storedHash))
        {
            return false;
        }

        // 1. BCrypt ($2a$, $2b$, $2y$) — standard format across the 640-account database
        if (IsBcryptPrefix(storedHash))
        {
            if (storedHash.Length != 60)
                return false;

            try
            {
                return BCrypt.Net.BCrypt.Verify(password, storedHash);
            }
            catch (Exception ex) when (ex is BCrypt.Net.SaltParseException or ArgumentException)
            {
                return false;
            }
        }

        // 2. Versioned PBKDF2$v2$<iterations>$<salt>$<hash>
        if (storedHash.StartsWith(VersionedPbkdf2Prefix, StringComparison.Ordinal))
        {
            string[] parts = storedHash.Split('$');
            if (parts.Length != 5 ||
                !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int iterations) ||
                iterations < 100_000 || iterations > 2_000_000)
            {
                return false;
            }

            return VerifyPbkdf2Parts(password, parts[3], parts[4], iterations);
        }

        // 3. Legacy PBKDF2$<salt>$<hash> (100k iterations, strict 16-byte salt & 32-byte key check)
        if (storedHash.StartsWith(LegacyPbkdf2Prefix, StringComparison.Ordinal))
        {
            string[] parts = storedHash.Split('$');
            if (parts.Length != 3)
                return false;

            return VerifyPbkdf2Parts(password, parts[1], parts[2], LegacyIterations);
        }

        // 4. Legacy SHA-256 64-char hex digest (constant-time comparison)
        if (storedHash.Length == 64)
        {
            try
            {
                byte[] expectedBytes = Convert.FromHexString(storedHash);
                if (expectedBytes.Length != 32)
                    return false;

                byte[] actualBytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
                return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsBcryptPrefix(string hash) =>
        hash.StartsWith("$2a$", StringComparison.Ordinal) ||
        hash.StartsWith("$2b$", StringComparison.Ordinal) ||
        hash.StartsWith("$2y$", StringComparison.Ordinal);

    private static bool VerifyPbkdf2Parts(string password, string saltB64, string hashB64, int iterations)
    {
        try
        {
            byte[] salt = Convert.FromBase64String(saltB64);
            byte[] expected = Convert.FromBase64String(hashB64);
            if (salt.Length != SaltSize || expected.Length != KeySize)
                return false;

            byte[] actual = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                KeySize);

            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
