using Alma.Contracts;
using RAG.Host.Hosting;

// Processo central do ALMA em background (doc, seções 5 e 7, Modo B):
// cria o canal de encerramento gracioso ANTES do host iniciar, para que o gerenciador de
// processos (CLI/bandeja) consiga sinalizar shutdown mesmo durante a inicialização.
AlmaPaths.EnsureRuntimeDirectories();
_ = new EventWaitHandle(false, EventResetMode.ManualReset, AlmaIpc.ShutdownEventName, out _);
Environment.SetEnvironmentVariable(AlmaIpc.ShutdownEventEnvironmentVariable, AlmaIpc.ShutdownEventName);

return await RagHostRunner.RunAsync(args);
