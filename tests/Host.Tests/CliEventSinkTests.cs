// Guardrail do sink de eventos da CLI: roteamento Core -> console sem I/O real.
using System.Text;
using Contracts.Constants;
using Contracts.Protocol;
using CorviCode.Cli;
using Xunit;

namespace Host.Tests;

public class CliEventSinkTests
{
    private static (CliEventSink Sink, StringBuilder Output) CreateSink(
        Func<ToolRequest, bool>? approval = null)
    {
        var output = new StringBuilder();
        var sink = new CliEventSink(new StringWriter(output))
        {
            ApprovalHandler = approval,

            // Sem quadros de timer durante os testes de rótulo/rota: a
            // animação tem teste próprio (SyncTextWriter + polling). Evita a
            // corrida entre o timer de 350 ms e a leitura não sincronizada.
            ThinkingIntervalMilliseconds = 10_000
        };
        return (sink, output);
    }

    /// <summary>Writer com lock próprio: leitura segura enquanto o timer escreve.</summary>
    private sealed class SyncTextWriter : TextWriter
    {
        private readonly StringBuilder _sb = new();
        private readonly object _gate = new();

        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public override void Write(string? value)
        {
            lock (_gate)
            {
                _sb.Append(value);
            }
        }

        // Em .NET 10, TextWriter.Write(char)/Write(ReadOnlySpan<char>) NÃO
        // passam pelo override de Write(string?): sem estes, o '\r' da
        // animação seria perdido e a asserção falharia.
        public override void Write(char value)
        {
            lock (_gate)
            {
                _sb.Append(value);
            }
        }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            lock (_gate)
            {
                _sb.Append(buffer);
            }
        }

        public override void WriteLine(string? value)
        {
            lock (_gate)
            {
                _sb.AppendLine(value);
            }
        }

        public override void Flush()
        {
        }

        public bool Contains(string value)
        {
            lock (_gate)
            {
                return _sb.ToString().Contains(value, StringComparison.Ordinal);
            }
        }

        public string Snapshot()
        {
            lock (_gate)
            {
                return _sb.ToString();
            }
        }
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(20);
        }

        return condition();
    }

    [Fact]
    public async Task StreamDelta_EscreveTextoSemQuebra()
    {
        var (sink, output) = CreateSink();

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("ola "));
        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("mundo"));

        Assert.Equal("ola mundo", output.ToString());
    }

    [Fact]
    public async Task StreamDeltaFinal_QuebraLinha()
    {
        var (sink, output) = CreateSink();

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("fim", Final: true));

        Assert.Equal(Environment.NewLine, output.ToString());
    }

    [Fact]
    public async Task StreamDeltaVazio_NaoEscreveNada()
    {
        var (sink, output) = CreateSink();

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta(string.Empty));

        Assert.Equal(string.Empty, output.ToString());
    }

    [Fact]
    public async Task ToolResult_LinhaComMarcador()
    {
        var (sink, output) = CreateSink();

        await sink.PublishAsync(EventTypes.ToolResult, new ToolResult("id", "read_file", true, "ok"));

        Assert.Contains("read_file", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ErrorEvent_LinhaComCodeEMessage()
    {
        var (sink, output) = CreateSink();

        await sink.PublishAsync(EventTypes.ErrorEvent, new ErrorInfo("llm_failure", "explodiu"));

        var text = output.ToString();
        Assert.Contains("llm_failure", text, StringComparison.Ordinal);
        Assert.Contains("explodiu", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolRequestSemDecisao_ApenasLinhaInformativa()
    {
        var (sink, output) = CreateSink();

        await sink.PublishAsync(
            EventTypes.ToolRequest,
            new ToolRequest("id", "search_code", "{}", "ReadOnly", RequiresDecision: false));

        var text = output.ToString();
        Assert.Contains("search_code", text, StringComparison.Ordinal);
        Assert.DoesNotContain("[Y]", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolRequestComDecisao_Aprovado_InvocaHandlerEConfirma()
    {
        ToolRequest? recebido = null;
        var (sink, output) = CreateSink(request =>
        {
            recebido = request;
            return true;
        });

        await sink.PublishAsync(
            EventTypes.ToolRequest,
            new ToolRequest("req-1", "edit_file", "{}", "Write", RequiresDecision: true));

        Assert.NotNull(recebido);
        Assert.Equal("req-1", recebido!.ToolRequestId);

        var text = output.ToString();
        Assert.Contains("edit_file", text, StringComparison.Ordinal);
        Assert.Contains("[Y]", text, StringComparison.Ordinal);
        Assert.Contains(Constants.Cli.ApprovalAccepted, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolRequestComDecisao_Negado_ConfirmaNegacao()
    {
        var (sink, output) = CreateSink(_ => false);

        await sink.PublishAsync(
            EventTypes.ToolRequest,
            new ToolRequest("req-2", "edit_file", "{}", "Write", RequiresDecision: true));

        Assert.Contains(Constants.Cli.ApprovalDenied, output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToolRequestComDecisao_SemHandler_NegaPorPadrao()
    {
        var (sink, output) = CreateSink();

        await sink.PublishAsync(
            EventTypes.ToolRequest,
            new ToolRequest("req-3", "edit_file", "{}", "Write", RequiresDecision: true));

        Assert.Contains(Constants.Cli.ApprovalDenied, output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BeginTurn_ComModelo_EscreveRotuloUmaUnicaVez()
    {
        var (sink, output) = CreateSink();
        sink.BeginTurn("qwen2.5:3b");

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("ola "));
        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("mundo"));

        var text = output.ToString();
        var expectedLabel = CliFormatter.AssistantLabel("qwen2.5:3b");
        Assert.Contains(expectedLabel, text, StringComparison.Ordinal);
        // O rótulo aparece uma única vez por turno.
        var first = text.IndexOf(expectedLabel, StringComparison.Ordinal);
        var last = text.LastIndexOf(expectedLabel, StringComparison.Ordinal);
        Assert.Equal(first, last);
        Assert.Contains("ola mundo", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BeginTurn_SemModelo_SemRotulo()
    {
        var (sink, output) = CreateSink();
        sink.BeginTurn(null);

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("oi"));

        var text = output.ToString();
        Assert.Contains("oi", text, StringComparison.Ordinal);
        Assert.DoesNotContain("(", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BeginTurn_AnimacaoPensando_EApagadaNoPrimeiroDelta()
    {
        var writer = new SyncTextWriter();
        var sink = new CliEventSink(writer) { ThinkingIntervalMilliseconds = 40 };
        sink.BeginTurn("m");

        // Polling com deadline: robusto sob carga (sem janela de tempo fixa).
        var showed = await WaitUntilAsync(
            () => writer.Contains("pensando"),
            TimeSpan.FromSeconds(2));

        Assert.True(showed, "a animação deveria escrever um quadro 'pensando'.");
        Assert.Contains('\r', writer.Snapshot());

        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("resposta"));

        // O quadro é apagado (espaços + \r) antes do texto visível.
        Assert.EndsWith("resposta", writer.Snapshot(), StringComparison.Ordinal);
        sink.EndTurn();
    }

    [Fact]
    public async Task EndTurn_Idempotente_EResetarTurno()
    {
        var (sink, output) = CreateSink();
        sink.BeginTurn("m");
        sink.EndTurn();
        sink.EndTurn(); // segunda vez não lança

        // Novo turno sem BeginTurn: sem rótulo, sem animação.
        output.Clear();
        await sink.PublishAsync(EventTypes.StreamDelta, new StreamDelta("seco"));
        Assert.DoesNotContain("pensando", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("(", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EventoDesconhecido_IgnoradoSemErro()
    {
        var (sink, output) = CreateSink();

        await sink.PublishAsync("tipo_inexistente", new { Algo = 1 });

        Assert.Equal(string.Empty, output.ToString());
    }

    [Fact]
    public async Task PayloadTipoErrado_NaoLanca()
    {
        var (sink, output) = CreateSink();

        // Tipo conhecido mas payload inválido: o guard try/catch descarta.
        await sink.PublishAsync(EventTypes.StreamDelta, "texto solto");

        Assert.Equal(string.Empty, output.ToString());
    }
}