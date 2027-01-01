using RAG.Ingestion;

namespace RAG.Ingestion.Tests;

public class SourcePathGuardTests
{
    [Fact]
    public void TryResolve_caminho_dentro_da_raiz_e_aceito()
    {
        var root = Path.Combine(Path.GetTempPath(), "rag-guard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var allowed = SourcePathGuard.TryResolve(root, "docs/arquivo.md", out var absolutePath, out var reason);

            Assert.True(allowed);
            Assert.Null(reason);
            Assert.StartsWith(Path.GetFullPath(root), absolutePath, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("../fora.md")]
    [InlineData("docs/../../fora.md")]
    [InlineData("/tmp/fora.md")]
    public void TryResolve_caminho_fora_da_raiz_e_rejeitado(string relativePath)
    {
        var root = Path.Combine(Path.GetTempPath(), "rag-guard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var allowed = SourcePathGuard.TryResolve(root, relativePath, out var absolutePath, out var reason);

            Assert.False(allowed);
            Assert.Equal(string.Empty, absolutePath);
            Assert.False(string.IsNullOrWhiteSpace(reason));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryResolve_com_entrada_vazia_e_rejeitado()
    {
        Assert.False(SourcePathGuard.TryResolve(string.Empty, "arquivo.md", out _, out var reason));
        Assert.False(SourcePathGuard.TryResolve(Path.GetTempPath(), "   ", out _, out _));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void TryResolve_link_simbolico_que_escapa_da_raiz_e_rejeitado()
    {
        var root = Path.Combine(Path.GetTempPath(), "rag-guard-" + Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(Path.GetTempPath(), "rag-fora-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secreto.txt"), "conteúdo");

        try
        {
            var linkPath = Path.Combine(root, "link.txt");

            try
            {
                File.CreateSymbolicLink(linkPath, Path.Combine(outside, "secreto.txt"));
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                // Sistema sem permissão para criar links: cenário coberto pelos testes de traversal.
                return;
            }

            var allowed = SourcePathGuard.TryResolve(root, "link.txt", out _, out var reason);

            Assert.False(allowed);
            Assert.Contains("fora da raiz", reason, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void TryResolve_link_em_diretorio_ancestral_que_escapa_e_rejeitado()
    {
        var root = Path.Combine(Path.GetTempPath(), "rag-guard-" + Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(Path.GetTempPath(), "rag-fora-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, "docs"));
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secreto.txt"), "conteúdo");

        try
        {
            var ancestorLink = Path.Combine(root, "docs", "atalho");

            try
            {
                Directory.CreateSymbolicLink(ancestorLink, outside);
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                // Sistema sem permissão para criar links: cenário coberto pelos testes de traversal.
                return;
            }

            var allowed = SourcePathGuard.TryResolve(root, "docs/atalho/secreto.txt", out _, out var reason);

            Assert.False(allowed);
            Assert.Contains("ancestral", reason, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("fora da raiz", reason, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void TryResolve_link_em_ancestral_para_dentro_da_raiz_e_aceito()
    {
        var root = Path.Combine(Path.GetTempPath(), "rag-guard-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, "real"));
        File.WriteAllText(Path.Combine(root, "real", "arquivo.md"), "conteúdo interno");

        try
        {
            var innerLink = Path.Combine(root, "atalho");

            try
            {
                Directory.CreateSymbolicLink(innerLink, Path.Combine(root, "real"));
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                // Sistema sem permissão para criar links: comportamento coberto pelo teste anterior.
                return;
            }

            var allowed = SourcePathGuard.TryResolve(root, "atalho/arquivo.md", out var absolutePath, out var reason);

            Assert.True(allowed);
            Assert.Null(reason);
            Assert.StartsWith(Path.GetFullPath(root), absolutePath, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryResolve_cadeia_de_links_com_salto_intermediario_fora_da_raiz_e_rejeitado()
    {
        var root = Path.Combine(Path.GetTempPath(), "rag-guard-" + Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(Path.GetTempPath(), "rag-fora-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
        Directory.CreateDirectory(Path.Combine(root, "real"));
        File.WriteAllText(Path.Combine(root, "real", "alvo.txt"), "conteúdo");
        File.WriteAllText(Path.Combine(outside, "ponte.txt"), "ponte");

        try
        {
            // root\salto -> fora (ponte); root\real\final -> root\salto (cadeia passa por fora).
            try
            {
                Directory.CreateSymbolicLink(Path.Combine(root, "salto"), outside);
                File.CreateSymbolicLink(Path.Combine(root, "real", "final.txt"), Path.Combine(root, "salto", "ponte.txt"));
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                return;
            }

            var allowed = SourcePathGuard.TryResolve(root, "real/final.txt", out _, out var reason);

            Assert.False(allowed);
            Assert.Contains("fora da raiz", reason, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            Directory.Delete(outside, recursive: true);
        }
    }
}
