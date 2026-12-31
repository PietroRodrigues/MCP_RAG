using System.Text;

namespace RAG.Ingestion;

/// <summary>
/// Normaliza o texto extraído antes do fragmentamento (etapa 4 do pipeline de ingestão):
/// quebras de linha consistentes, remoção de caracteres de controle e colapso de linhas em branco excessivas.
/// </summary>
public static class TextNormalizer
{
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var builder = new StringBuilder(text.Length);
        var blankLines = 0;

        foreach (var rawLine in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var withoutControls = new string(rawLine.Where(character => !char.IsControl(character) || character == '\t').ToArray());
            var line = withoutControls.TrimEnd();

            if (line.Length == 0)
            {
                blankLines++;

                // Mantém no máximo uma linha em branco consecutiva.
                if (blankLines > 1)
                {
                    continue;
                }
            }
            else
            {
                blankLines = 0;
            }

            // AppendLine usaria Environment.NewLine; a normalização exige LF explícito.
            builder.Append(line).Append('\n');
        }

        return builder.ToString().TrimEnd();
    }
}
