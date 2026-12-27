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
            "src/Cli/CliTurnService.cs",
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
    // são puros — não referenciam Terminal.Gui. As camadas são criadas nas
    // tarefas RF; o guardrail vale desde já (verde por vacuidade até lá).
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
                var code = File.ReadAllText(file);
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
            var code = File.ReadAllText(file);
            Assert.DoesNotContain("Core.Engine", code, StringComparison.Ordinal);
            Assert.DoesNotContain("Core.Abstractions", code, StringComparison.Ordinal);
            Assert.DoesNotContain("Infrastructure.", code, StringComparison.Ordinal);
        }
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
            Assert.DoesNotContain("Harness", code, StringComparison.Ordinal);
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

