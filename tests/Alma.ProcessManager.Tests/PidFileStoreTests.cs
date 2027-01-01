using Alma.ProcessManager;

namespace Alma.ProcessManager.Tests;

public class PidFileStoreTests
{
    [Fact]
    public void Read_sem_arquivo_retorna_null()
    {
        var path = Path.Combine(Path.GetTempPath(), "alma-pid-" + Guid.NewGuid().ToString("N"));

        var store = new PidFileStore(path);

        Assert.Null(store.Read());
    }

    [Fact]
    public void Write_e_Read_persistem_o_pid()
    {
        var path = Path.Combine(Path.GetTempPath(), "alma-pid-" + Guid.NewGuid().ToString("N"));

        try
        {
            var store = new PidFileStore(path);
            store.Write(4242);

            Assert.Equal(4242, store.Read());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Write_sobrescreve_pid_anterior_de_forma_atomica()
    {
        var path = Path.Combine(Path.GetTempPath(), "alma-pid-" + Guid.NewGuid().ToString("N"));

        try
        {
            var store = new PidFileStore(path);
            store.Write(111);
            store.Write(222);

            Assert.Equal(222, store.Read());
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Clear_remove_o_arquivo_e_eh_idempotente()
    {
        var path = Path.Combine(Path.GetTempPath(), "alma-pid-" + Guid.NewGuid().ToString("N"));

        var store = new PidFileStore(path);
        store.Write(99);
        store.Clear();

        Assert.Null(store.Read());

        store.Clear(); // idempotente
        Assert.Null(store.Read());
    }

    [Fact]
    public void Read_com_conteudo_invalido_retorna_null()
    {
        var path = Path.Combine(Path.GetTempPath(), "alma-pid-" + Guid.NewGuid().ToString("N"));

        try
        {
            File.WriteAllText(path, "não é um pid");
            var store = new PidFileStore(path);

            Assert.Null(store.Read());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
