using System.Security.Cryptography;
using System.Text;
using AeroFly.Web.Application.Common;

namespace AeroFly.Web.Infrastructure.Security;

public sealed class BCryptPasswordHasher : IPasswordHasher
{
    private const int WorkFactor = 12;

    public string Hash(string plainTextPassword)
    {
        if (string.IsNullOrEmpty(plainTextPassword))
            throw new ArgumentException("Password cannot be empty.", nameof(plainTextPassword));

        return BCrypt.Net.BCrypt.HashPassword(plainTextPassword, WorkFactor);
    }

    public bool Verify(string plainTextPassword, string passwordHash)
    {
        if (string.IsNullOrEmpty(plainTextPassword) || string.IsNullOrEmpty(passwordHash))
            return false;

        return BCrypt.Net.BCrypt.Verify(plainTextPassword, passwordHash);
    }
}

public sealed class TokenSecurityService : ITokenSecurityService
{
    public string GenerateOpaqueToken(int numBytes = 48)
    {
        var bytes = RandomNumberGenerator.GetBytes(numBytes);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    public string GenerateSixDigitOtp()
    {
        return RandomNumberGenerator.GetInt32(100000, 1000000).ToString("D6");
    }

    public string ComputeSha256Hex(string rawValue)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawValue));
        return Convert.ToHexString(hash);
    }

    public bool FixedTimeEqualsHex(string rawInput, string expectedSha256Hex)
    {
        if (string.IsNullOrEmpty(rawInput) || string.IsNullOrEmpty(expectedSha256Hex))
            return false;

        var computed = SHA256.HashData(Encoding.UTF8.GetBytes(rawInput));
        byte[] expected;
        try
        {
            expected = Convert.FromHexString(expectedSha256Hex);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(computed, expected);
    }
}
