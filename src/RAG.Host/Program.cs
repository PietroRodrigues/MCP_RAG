using RAG.Host.Hosting;

// Ponto de entrada mantido mínimo: o bootstrap real vive em RagHostRunner, compartilhado com
// Alma.Service (doc, seção 17 — sem duplicação de composition root entre Host e serviço).
return await RagHostRunner.RunAsync(args);

// Necessário para que WebApplicationFactory consiga referenciar o ponto de entrada nos testes de host.
public partial class Program;
