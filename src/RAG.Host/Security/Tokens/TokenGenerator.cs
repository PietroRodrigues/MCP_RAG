using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;
using RAG.Host.Security.Tokens.Models;

namespace RAG.Host.Security.Tokens;

/// <summary>
/// Gera e valida estruturalmente tokens opacos de Harness.
/// Formato: ALMA.{credId}.{random}.{timestamp}.{signature}
/// O segredo não está no token em si; a autorização depende do hash+sald armazenado no store.
/// </summary>
public sealed class TokenGenerator
{
    private const string TokenPrefix = "ALMA";
    private const int RandomBytesLength = 32;
    private readonly RagAuthenticationOptions _options;
    private readonly byte[] _signingKey;

    public TokenGenerator(IOptions<RagAuthenticationOptions> options)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _signingKey = GetOrDeriveSigningKey(_options);
    }

    public GeneratedToken GenerateToken(Guid credentialId)
    {
        if (credentialId == Guid.Empty)
            throw new ArgumentException("CredentialId inválido.", nameof(credentialId));

        var credPart = Base64UrlEncode(credentialId.ToByteArray());
        var randomPart = Base64UrlEncode(RandomNumberGenerator.GetBytes(RandomBytesLength));
        var issuedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var timestampPart = Base64UrlEncode(BitConverter.GetBytes(issuedAt));

        var payload = $"{credPart}.{randomPart}.{timestampPart}";
        var signaturePart = Base64UrlEncode(ComputeHmac(Encoding.UTF8.GetBytes(payload)));
        var token = $"{TokenPrefix}.{payload}.{signaturePart}";

        var salt = RandomNumberGenerator.GetBytes(16);
        var tokenHash = HashToken(token, salt);
        return new GeneratedToken(token, tokenHash, Convert.ToBase64String(salt), issuedAt);
    }

    public bool TryReadCredentialId(string token, out Guid credentialId)
    {
        credentialId = Guid.Empty;
        if (!TryParse(token, out var parts))
            return false;

        try
        {
            var bytes = Base64UrlDecode(parts.CredentialId);
            if (bytes.Length != 16) return false;
            credentialId = new Guid(bytes);
            return credentialId != Guid.Empty;
        }
        catch
        {
            return false;
        }
    }

    public bool ValidateSignatureAndExpiry(string token, out long issuedAtUnix)
    {
        issuedAtUnix = 0;
        if (!TryParse(token, out var parts))
            return false;

        var payload = $"{parts.CredentialId}.{parts.Random}.{parts.Timestamp}";
        var expected = ComputeHmac(Encoding.UTF8.GetBytes(payload));
        byte[] provided;
        try { provided = Base64UrlDecode(parts.Signature); }
        catch { return false; }

        if (!CryptographicOperations.FixedTimeEquals(expected, provided))
            return false;

        try
        {
            var tsBytes = Base64UrlDecode(parts.Timestamp);
            if (tsBytes.Length != 8) return false;
            issuedAtUnix = BitConverter.ToInt64(tsBytes, 0);
        }
        catch { return false; }

        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(issuedAtUnix).AddHours(_options.TokenExpirationHours);
        if (expiresAt <= DateTimeOffset.UtcNow)
            return false;

        return true;
    }

    public static string HashTokenForVerification(string token, string saltBase64)
    {
        var salt = Convert.FromBase64String(saltBase64);
        return HashToken(token, salt);
    }

    public static bool FixedTimeEqualsBase64(string leftBase64, string rightBase64)
    {
        byte[] left;
        byte[] right;
        try
        {
            left = Convert.FromBase64String(leftBase64);
            right = Convert.FromBase64String(rightBase64);
        }
        catch
        {
            return false;
        }

        if (left.Length != right.Length) return false;
        return CryptographicOperations.FixedTimeEquals(left, right);
    }

    private bool TryParse(string token, out TokenParts parts)
    {
        parts = default;
        if (string.IsNullOrWhiteSpace(token)) return false;
        var segments = token.Split('.');
        // ALMA.cred.random.ts.sig
        if (segments.Length != 5) return false;
        if (!string.Equals(segments[0], TokenPrefix, StringComparison.Ordinal)) return false;
        if (segments.Skip(1).Any(string.IsNullOrWhiteSpace)) return false;
        parts = new TokenParts(segments[1], segments[2], segments[3], segments[4]);
        return true;
    }

    private readonly record struct TokenParts(string CredentialId, string Random, string Timestamp, string Signature);

    private byte[] GetOrDeriveSigningKey(RagAuthenticationOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.SigningKeyBase64))
        {
            var key = Convert.FromBase64String(options.SigningKeyBase64);
            if (key.Length < 32)
                throw new InvalidOperationException("SigningKeyBase64 deve ter pelo menos 32 bytes (256 bits).");
            return key;
        }

        // Apenas para desenvolvimento local: chave determinística por máquina.
        // Em rede/produção, configure SigningKeyBase64 explicitamente.
        var machineId = Encoding.UTF8.GetBytes($"{Environment.MachineName}|{Environment.UserDomainName}|{Environment.OSVersion}");
        var salt = SHA256.HashData(Encoding.UTF8.GetBytes("ALMA-RAG-SIGNING-SALT-v1"));
        return Rfc2898DeriveBytes.Pbkdf2(machineId, salt, 100_000, HashAlgorithmName.SHA256, 32);
    }

    private byte[] ComputeHmac(byte[] payload)
    {
        using var hmac = new HMACSHA256(_signingKey);
        return hmac.ComputeHash(payload);
    }

    private static string HashToken(string token, byte[] salt)
    {
        var tokenBytes = Encoding.UTF8.GetBytes(token);
        var combined = new byte[tokenBytes.Length + salt.Length];
        Buffer.BlockCopy(tokenBytes, 0, combined, 0, tokenBytes.Length);
        Buffer.BlockCopy(salt, 0, combined, tokenBytes.Length, salt.Length);
        return Convert.ToBase64String(SHA256.HashData(combined));
    }

    private static string Base64UrlEncode(byte[] input)
        => Convert.ToBase64String(input).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + ((4 - padded.Length % 4) % 4), '=');
        return Convert.FromBase64String(padded);
    }
}

public sealed record GeneratedToken(string Token, string TokenHash, string Salt, long IssuedAtUnix);
