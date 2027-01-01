using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;
using RAG.Host.Security.Tokens.Models;

namespace RAG.Host.Security.Tokens;

/// <summary>
/// Gera tokens criptograficamente seguros para Harnesses.
/// Formato: ALMA.{base64url(random)}.{base64url(timestamp)}.{base64url(signature)}
/// O token em si NÃO contém dados sensíveis - apenas um identificador opaco.
/// A validação é feita via hash armazenado no TokenStore.
/// </summary>
public sealed class TokenGenerator
{
    private const string TokenPrefix = "ALMA";
    private const int RandomBytesLength = 32; // 256 bits de entropia
    private readonly RagAuthenticationOptions _options;
    private readonly byte[] _signingKey;

    public TokenGenerator(IOptions<RagAuthenticationOptions> options)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _signingKey = GetOrDeriveSigningKey(_options);
    }

    /// <summary>
    /// Gera um novo token seguro e retorna o token em claro + o hash para armazenamento.
    /// </summary>
    public (string Token, string TokenHash, string Salt) GenerateToken()
    {
        // Gera parte aleatória criptograficamente segura
        var randomBytes = RandomNumberGenerator.GetBytes(RandomBytesLength);
        var randomPart = Base64UrlEncode(randomBytes);

        // Timestamp de emissão (segundos desde epoch)
        var issuedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var timestampPart = Base64UrlEncode(BitConverter.GetBytes(issuedAt));

        // Payload para assinatura: random + timestamp
        var payload = $"{randomPart}.{timestampPart}";
        var payloadBytes = Encoding.UTF8.GetBytes(payload);

        // Assinatura HMAC-SHA256
        var signature = ComputeHmac(payloadBytes);
        var signaturePart = Base64UrlEncode(signature);

        // Token final: ALMA.{random}.{timestamp}.{signature}
        var token = $"{TokenPrefix}.{randomPart}.{timestampPart}.{signaturePart}";

        // Hash para armazenamento (SHA-256 com salt)
        var salt = RandomNumberGenerator.GetBytes(16);
        var tokenHash = HashToken(token, salt);

        return (token, tokenHash, Convert.ToBase64String(salt));
    }

    /// <summary>
    /// Valida a estrutura e assinatura de um token (sem consultar store).
    /// </summary>
    public bool ValidateTokenStructure(string token, out TokenClaims? claims)
    {
        claims = null;

        if (string.IsNullOrWhiteSpace(token))
            return false;

        var parts = token.Split('.');
        if (parts.Length != 4 || parts[0] != TokenPrefix)
            return false;

        var randomPart = parts[1];
        var timestampPart = parts[2];
        var signaturePart = parts[3];

        // Recria payload e verifica assinatura
        var payload = $"{randomPart}.{timestampPart}";
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var expectedSignature = ComputeHmac(payloadBytes);
        var providedSignature = Base64UrlDecode(signaturePart);

        if (!CryptographicOperations.FixedTimeEquals(expectedSignature, providedSignature))
            return false;

        // Decodifica timestamp
        var timestampBytes = Base64UrlDecode(timestampPart);
        if (timestampBytes.Length != 8)
            return false;

        var issuedAt = BitConverter.ToInt64(timestampBytes, 0);
        var issuedAtDate = DateTimeOffset.FromUnixTimeSeconds(issuedAt);

        // Verifica expiração
        var expiresAt = issuedAt + (_options.TokenExpirationHours * 3600L);
        if (expiresAt > 0 && DateTimeOffset.FromUnixTimeSeconds(expiresAt) < DateTimeOffset.UtcNow)
            return false;

        // Estrutura válida - claims serão preenchidos pelo TokenValidator consultando o store
        claims = new TokenClaims
        {
            CredentialId = Guid.Empty, // Será preenchido pelo validator
            Identity = string.Empty,   // Será preenchido pelo validator
            Scopes = Array.Empty<string>(),
            Permissions = Array.Empty<string>(),
            IssuedAt = issuedAt,
            ExpiresAt = expiresAt
        };

        return true;
    }

    private byte[] GetOrDeriveSigningKey(RagAuthenticationOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.SigningKeyBase64))
        {
            var key = Convert.FromBase64String(options.SigningKeyBase64);
            if (key.Length < 32)
                throw new InvalidOperationException("SigningKeyBase64 deve ter pelo menos 32 bytes (256 bits).");
            return key;
        }

        // Deriva chave a partir de machine-specific data (para desenvolvimento)
        // Em produção, SEMPRE configure SigningKeyBase64 no appsettings
        var machineId = GetMachineSpecificEntropy();
        var salt = SHA256.HashData(Encoding.UTF8.GetBytes("ALMA-SALT-" + Environment.MachineName));
        return Rfc2898DeriveBytes.Pbkdf2(machineId, salt, 100_000, HashAlgorithmName.SHA256, 32);
    }

    private static byte[] GetMachineSpecificEntropy()
    {
        // Combina informações da máquina para derivar chave determinística por máquina
        var data = new List<byte>();
        data.AddRange(Encoding.UTF8.GetBytes(Environment.MachineName));
        data.AddRange(Encoding.UTF8.GetBytes(Environment.UserDomainName));
        data.AddRange(BitConverter.GetBytes(Environment.OSVersion.Version.Major));
        data.AddRange(BitConverter.GetBytes(Environment.OSVersion.Version.Minor));
        return SHA256.HashData(data.ToArray());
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
        var hash = SHA256.HashData(combined);
        return Convert.ToBase64String(hash);
    }

    public static string HashTokenForVerification(string token, string saltBase64)
    {
        var salt = Convert.FromBase64String(saltBase64);
        return HashToken(token, salt);
    }

    private static string Base64UrlEncode(byte[] input)
        => Convert.ToBase64String(input).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        var padded = input.PadRight(input.Length + (4 - input.Length % 4) % 4, '=')
                          .Replace('-', '+')
                          .Replace('_', '/');
        return Convert.FromBase64String(padded);
    }
}