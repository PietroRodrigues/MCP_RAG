using Alma.CLI;

namespace Alma.CLI.Tests;

public class PathEnvironmentTests
{
    [Fact]
    public void ContainsEntry_detecta_entrada_ignorando_caso_e_barra_final()
    {
        var current = @"C:\Tools;C:\Users\alma\bin\";

        Assert.True(PathEnvironment.ContainsEntry(current, @"c:\users\alma\bin"));
        Assert.False(PathEnvironment.ContainsEntry(current, @"C:\Outros"));
    }

    [Fact]
    public void MergeEntry_adiciona_sem_duplicar()
    {
        var merged = PathEnvironment.MergeEntry(@"C:\Tools", @"C:\Alma\bin");

        Assert.Equal(@"C:\Tools;C:\Alma\bin", merged);
        Assert.Null(PathEnvironment.MergeEntry(@"C:\Tools;C:\Alma\bin", @"C:\Alma\bin\"));
    }

    [Fact]
    public void MergeEntry_com_path_vazio_retorna_apenas_a_nova_entrada()
    {
        Assert.Equal(@"C:\Alma\bin", PathEnvironment.MergeEntry(string.Empty, @"C:\Alma\bin"));
    }

    [Fact]
    public void WithoutEntry_remove_apenas_a_entrada_alvo_e_preserva_as_demais()
    {
        var current = @"C:\Tools;C:\Alma\bin;C:\Dev";

        var updated = PathEnvironment.WithoutEntry(current, @"c:\alma\bin");

        Assert.Equal(@"C:\Tools;C:\Dev", updated);
        Assert.Equal(current, PathEnvironment.WithoutEntry(current, @"C:\Inexistente"));
    }
}
