using System.Security.Cryptography;
using System.Text;

namespace RAG.Infrastructure.Security;

/// <summary>
/// Proteção da chave de assinatura com DPAPI (CurrentUser) — doc, seção 11
/// ("Para credenciais armazenadas no Windows, avalie DPAPI ou armazenamento seguro equivalente").
/// A chave NUNCA fica em texto claro em disco; o arquivo protegido é vinculado ao usuário Windows.
/// </summary>
public static class SigningKeyProtector
{
    /// <summary>Arquivo com a chave cifrada (DPAPI), por usuário.</summary>
    public static string ProtectedFilePath { get; } = Path.Combine(
        Alma.Contracts.AlmaPaths.DataDirectory,
        "signing.key");

    /// <summary>Gera uma chave de 256 bits e persiste cifrada. Retorna a chave em Base64.</summary>
    public static string GenerateAndStore()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        WriteProtected(key);
        return Convert.ToBase64String(key);
    }

    /// <summary>Carrega a chave protegida; null quando inexistente ou ilegível.</summary>
    public static string? LoadBase64()
    {
        if (!File.Exists(ProtectedFilePath))
        {
            return null;
        }

        try
        {
            var encrypted = File.ReadAllBytes(ProtectedFilePath);
            var key = ProtectedOperation.Unprotect(encrypted);
            return Convert.ToBase64String(key);
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void WriteProtected(byte[] key)
    {
        var directory = Path.GetDirectoryName(ProtectedFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var encrypted = ProtectedOperation.Protect(key);
        var temporary = ProtectedFilePath + ".tmp";
        File.WriteAllBytes(temporary, encrypted);
        File.Move(temporary, ProtectedFilePath, overwrite: true);
    }
}

/// <summary>Isolamento do DPAPI para manter o resto do código multiplataforma.</summary>
internal static class ProtectedOperation
{
    public static byte[] Protect(byte[] data)
    {
        if (OperatingSystem.IsWindows())
        {
            return System.Security.Cryptography.ProtectedData.Protect(data, Encoding.UTF8.GetBytes("ALMA-RAG"), DataProtectionScope.CurrentUser);
        }

        throw new PlatformNotSupportedException("Proteção de chave via DPAPI é suportada apenas no Windows.");
    }

    public static byte[] Unprotect(byte[] data)
    {
        if (OperatingSystem.IsWindows())
        {
            return System.Security.Cryptography.ProtectedData.Unprotect(data, Encoding.UTF8.GetBytes("ALMA-RAG"), DataProtectionScope.CurrentUser);
        }

        throw new PlatformNotSupportedException("Proteção de chave via DPAPI é suportada apenas no Windows.");
    }
}
