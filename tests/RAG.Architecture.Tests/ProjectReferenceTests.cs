using System.Xml.Linq;

namespace RAG.Architecture.Tests;

/// <summary>
/// Garante as regras de dependência definidas na ADR-0004 e no documento de arquitetura:
/// Domain isolado, Host como único composition root, MCP.Server sem Infrastructure e ausência de ciclos.
/// </summary>
public class ProjectReferenceTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RAG.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
               ?? throw new InvalidOperationException("Não foi possível localizar RAG.sln a partir do diretório de teste.");
    }

    private static Dictionary<string, List<string>> LoadProjectReferences()
    {
        var references = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var projectPath in Directory.EnumerateFiles(RepositoryRoot, "*.csproj", SearchOption.AllDirectories))
        {
            var segments = projectPath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segments.Contains("obj", StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var projectName = Path.GetFileNameWithoutExtension(projectPath);

            var projectReferences = XDocument.Load(projectPath)
                .Descendants("ProjectReference")
                .Select(element => element.Attribute("Include")?.Value)
                .Where(value => value is not null)
                .Select(value => Path.GetFileNameWithoutExtension(value!))
                .ToList();

            references[projectName] = projectReferences;
        }

        return references;
    }

    [Fact]
    public void Domain_nao_depende_de_outro_projeto()
    {
        var references = LoadProjectReferences();

        Assert.True(references.ContainsKey("RAG.Domain"), "Projeto RAG.Domain não encontrado na solution.");
        Assert.Empty(references["RAG.Domain"]);
    }

    [Fact]
    public void Nenhum_projeto_de_src_referencia_o_Host()
    {
        var references = LoadProjectReferences();

        // Exceção documentada (ADR-0004): Alma.Service é o processo de produto que hospeda o
        // RAG.Host em background; nenhum outro projeto de src pode referenciar o Host.
        var allowedHostConsumers = new[] { "Alma.Service" };

        var violations = references
            .Where(entry => !entry.Key.EndsWith(".Tests", StringComparison.Ordinal) && entry.Key != "RAG.Host")
            .Where(entry => !allowedHostConsumers.Contains(entry.Key, StringComparer.Ordinal))
            .Where(entry => entry.Value.Contains("RAG.Host", StringComparer.Ordinal))
            .Select(entry => entry.Key)
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void McpServer_nao_referencia_Infrastructure()
    {
        var references = LoadProjectReferences();

        Assert.DoesNotContain("RAG.Infrastructure", references["RAG.MCP.Server"]);
    }

    [Fact]
    public void Grafo_de_referencias_nao_possui_ciclos()
    {
        var references = LoadProjectReferences();
        var state = new Dictionary<string, int>(StringComparer.Ordinal);

        void Visit(string project)
        {
            state[project] = 1; // em visita

            foreach (var dependency in references[project])
            {
                if (!references.ContainsKey(dependency))
                {
                    continue;
                }

                Assert.NotEqual(1, state.GetValueOrDefault(dependency));
                Visit(dependency);
            }

            state[project] = 2; // concluído
        }

        foreach (var project in references.Keys)
        {
            if (state.GetValueOrDefault(project) == 0)
            {
                Visit(project);
            }
        }
    }
}
