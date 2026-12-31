using RAG.Domain.Enums;
using RAG.Ingestion;

namespace RAG.Ingestion.Tests;

public class DocumentKindDetectorTests
{
    [Theory]
    [InlineData("docs/arquitetura.md", DocumentKind.Markdown)]
    [InlineData("docs/NOTES.MARKDOWN", DocumentKind.Markdown)]
    [InlineData("docs/notas.txt", DocumentKind.PlainText)]
    [InlineData("src/Program.cs", DocumentKind.Code)]
    [InlineData("src/appsettings.json", DocumentKind.Code)]
    [InlineData("infra/deploy.yaml", DocumentKind.Code)]
    [InlineData("assets/logo.png", DocumentKind.Unknown)]
    [InlineData("bin/app.dll", DocumentKind.Unknown)]
    [InlineData("sem-extensao", DocumentKind.Unknown)]
    public void Detect_classifica_pela_extensao(string path, DocumentKind expected) =>
        Assert.Equal(expected, DocumentKindDetector.Detect(path));
}
