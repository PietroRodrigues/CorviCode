// Guardrails da arquitetura alvo: árvore, fronteiras e contrato v1.
using Xunit;

namespace Host.Tests;

public class StructureTests
{
    [Fact]
    public void ArvoreAlvo_Existe()
    {
        var root = FindRoot();

        string[] paths =
        [
            "CorviCode.slnx",
            ".env.example",
            "src/CorviCode.csproj",
            "src/Program.cs",
            "src/Cli/CliOptions.cs",
            "src/Cli/CliFormatter.cs",
            "src/App/TurnService.cs",
            "src/Tui/App/TuiApplication.cs",
            "src/Tui/App/TerminalGuiLayout.cs",
            "src/Tui/Views/ChatView.cs",
            "src/Tui/Views/InputView.cs",
            "src/Tui/Views/StatusBarView.cs",
            "src/Tui/Views/TabBarView.cs",
            "src/Tui/Views/ApprovalView.cs",
            "src/Tui/Views/CommandMenuView.cs",
            "src/Tui/Services/TuiEventSink.cs",
            "src/Tui/Services/EnvironmentLabelProvider.cs",
            "src/Tui/Services/HostLogReader.cs",
            "src/Cli/CliEventSink.cs",
            "src/Cli/CliRepl.cs",
            "src/Cli/CliApplication.cs",
            "src/Contracts/Constants/Constants.Cli.cs",
            "src/Process/GitBranchReader.cs",
            "src/Contracts/Models/SessionMetadata.cs",
            "src/Core/Engine/AgentOrchestrator.cs",
            "src/Infrastructure/Llm/OllamaProvider.cs",
            "src/Infrastructure/Persistence/SessionPaths.cs",
            "src/Infrastructure/Persistence/TranscriptStore.cs",
            "src/Infrastructure/Persistence/SqliteSessionRepository.cs",
            "src/Infrastructure/Persistence/MigrationRunner.cs",
            "tests/Core.Tests/Core.Tests.csproj",
            "tests/Infrastructure.Tests/Infrastructure.Tests.csproj",
            "tests/Host.Tests/Host.Tests.csproj"
        ];

        Assert.All(paths, path => Assert.True(File.Exists(Path.Combine(root, path)), $"Arquivo ausente: {path}"));
        Assert.False(Directory.Exists(Path.Combine(root, "Pi.App")), "A pasta legada Pi.App/ ainda existe.");
    }

    // RNF-04 (§10.1 do docs/BacklogTUI.md): estado e serviços de integração
    // são puros — não referenciam a biblioteca de UI. As camadas são criadas
    // nas tarefas RF; o guardrail vale desde já (verde até lá).
    [Fact]
    public void Tui_CamadasPuras_NaoReferenciamTerminalGui()
    {
        var root = FindRoot();
        var pureLayers = new[] { "src/Tui/State", "src/Tui/Services" };

        foreach (var layer in pureLayers)
        {
            var directory = Path.Combine(
                root,
                layer.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            {
                var code = StripComments(File.ReadAllText(file));
                Assert.DoesNotContain(
                    "Terminal.Gui",
                    code,
                    StringComparison.Ordinal);
            }
        }
    }

    // RNF-04 (§10.3): views não chamam o Core diretamente — apenas via
    // TurnService/TuiEventSink (contratos de serviço).
    [Fact]
    public void Tui_Views_NaoChamamCoreDiretamente()
    {
        var root = FindRoot();
        var views = Path.Combine(
            root,
            "src/Tui/Views".Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(views))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(views, "*.cs", SearchOption.AllDirectories))
        {
            var code = StripComments(File.ReadAllText(file));
            Assert.DoesNotContain("Core.Engine", code, StringComparison.Ordinal);
            Assert.DoesNotContain("Core.Abstractions", code, StringComparison.Ordinal);
            Assert.DoesNotContain("Infrastructure.", code, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Apaga comentários (// e /* */) preservando o resto do código, para que
    /// menções documentais não disparem os guardrails de fronteira.
    /// </summary>
    private static string StripComments(string code)
    {
        var result = new System.Text.StringBuilder(code.Length);
        var index = 0;

        while (index < code.Length)
        {
            var c = code[index];
            var next = index + 1 < code.Length ? code[index + 1] : '\0';

            if (c == '/' && next == '/')
            {
                while (index < code.Length && code[index] != '\n')
                {
                    result.Append(' ');
                    index += 1;
                }

                continue;
            }

            if (c == '/' && next == '*')
            {
                result.Append("  ");
                index += 2;
                while (index < code.Length &&
                       !(code[index] == '*' && index + 1 < code.Length && code[index + 1] == '/'))
                {
                    result.Append(code[index] == '\n' ? '\n' : ' ');
                    index += 1;
                }

                result.Append("  ");
                index += 2;
                continue;
            }

            // String verbatim (@"..."): só "" duplo fecha; sem escapes.
            if (c == '@' && next == '"')
            {
                result.Append("@\"");
                index += 2;
                while (index < code.Length)
                {
                    if (code[index] == '"')
                    {
                        if (index + 1 < code.Length && code[index + 1] == '"')
                        {
                            result.Append("\"\"");
                            index += 2;
                            continue;
                        }

                        result.Append('"');
                        index += 1;
                        break;
                    }

                    result.Append(code[index]);
                    index += 1;
                }

                continue;
            }

            // String normal e char literal: preserva escapes com backslash.
            if (c == '"' || c == '\'')
            {
                result.Append(c);
                index += 1;
                while (index < code.Length)
                {
                    if (code[index] == '\\')
                    {
                        result.Append(code[index]);
                        index += 1;
                        if (index < code.Length)
                        {
                            result.Append(code[index]);
                            index += 1;
                        }

                        continue;
                    }

                    if (code[index] == c)
                    {
                        result.Append(c);
                        index += 1;
                        break;
                    }

                    result.Append(code[index]);
                    index += 1;
                }

                continue;
            }

            result.Append(c);
            index += 1;
        }

        return result.ToString();
    }

    // FIX_TUI_MENU_CONT P2: a troca de modelo roda fora da thread de UI e a
    // sessão de origem (sessionId + store) é capturada na UI por
    // ScheduleModelSwitch ANTES do StartDetached. Consultar _tabs.ActiveId
    // dentro da operação redirecionaria a troca para a aba ativa no momento
    // da execução (condição de corrida com troca rápida de aba) — este
    // guardrail estrutural impede a reintrodução da corrida. O cenário
    // comportamental completo (selecionar em A → trocar para B → concluir →
    // A foi usada) depende do TuiApplication com driver real e é validação
    // funcional (doc §5 Etapa D), não unit-testável na arquitetura atual.
    [Fact]
    public void SwitchModelAsync_RodaForaDaUiSemConsultarAbaAtiva()
    {
        var root = FindRoot();
        var source = File.ReadAllText(Path.Combine(
            root, "src", "Tui", "App", "TuiApplication.cs"));

        var body = ExtractMethodBody(
            source, "private async Task SwitchModelAsync(");

        // Nem a aba ativa nem o store "corrente": tudo vem por parâmetro.
        Assert.DoesNotContain("_tabs", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ActiveStore", body, StringComparison.Ordinal);

        // A sessão de origem é a recebida explicitamente.
        Assert.Contains(
            "turns.SwitchModelAsync(sessionId,", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// Extrai o corpo (chaves balanceadas) do método cuja assinatura é
    /// informada — guardrail estrutural pontual, sem parser completo.
    /// </summary>
    private static string ExtractMethodBody(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"assinatura não encontrada: {signature}");

        var open = source.IndexOf('{', start);
        Assert.True(open >= 0, $"corpo não encontrado: {signature}");

        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            if (source[i] == '{')
            {
                depth++;
            }
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source[(open + 1)..i];
                }
            }
        }

        throw new InvalidOperationException($"chaves desbalanceadas em: {signature}");
    }

    [Fact]
    public void Core_NaoReferenciaCamadasExternas()
    {
        var root = FindRoot();
        var core = Path.Combine(root, "src", "Core");

        foreach (var file in Directory.EnumerateFiles(core, "*.cs", SearchOption.AllDirectories))
        {
            var code = File.ReadAllText(file);
            Assert.DoesNotContain("Infrastructure", code, StringComparison.Ordinal);
            Assert.DoesNotContain("CorviCode", code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CodigoCSharp_NaoContemReferenciasLegadas()
    {
        var root = FindRoot();

        foreach (var directory in new[] { Path.Combine(root, "src"), Path.Combine(root, "tests") })
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == nameof(StructureTests) + ".cs")
                {
                    continue;
                }

                var code = File.ReadAllText(file);
                Assert.DoesNotContain("Pi.App", code, StringComparison.Ordinal);
                Assert.DoesNotContain("BodyTools", code, StringComparison.Ordinal);
            }
        }
    }

    private static string FindRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(start);

            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "CorviCode.slnx")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        throw new DirectoryNotFoundException("Raiz do repositório (CorviCode.slnx) não encontrada.");
    }
}

