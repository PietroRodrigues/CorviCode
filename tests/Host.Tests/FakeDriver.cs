// Infra de testes da TUI (RNF-06/D3): driver fake determinístico para
// validar layout/foco/render sem console real.
// Port de git show a6574da:tests/Tui.Tests/FakeDriver.cs (namespace adaptado
// para Host.Tests; decisão D3 do docs/BacklogTUI.md).
using System.Collections.Concurrent;
using System.Drawing;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Drawing;
using Terminal.Gui.Time;
using Terminal.Gui.ViewBase;

namespace Host.Tests;

internal sealed class FakeOutput : IOutput
{
    public bool Force16Colors { get; set; }
    public bool IsLegacyConsole { get; set; }
    public bool UseKittyGraphics { get; set; }
    public Size Size { get; private set; } = new(80, 24);
    public ConcurrentQueue<SixelToRender> Sixels { get; } = new();

    public ConcurrentQueue<SixelToRender> GetSixels() => Sixels;
    public Size GetSize() => Size;
    public void SetSize(int width, int height) => Size = new Size(width, height);
    public void SetCursor(Cursor cursor) { }
    public Cursor GetCursor() => new();
    public void Write(ReadOnlySpan<char> text) { }
    public void Suspend() { }
    public void Write(IOutputBuffer outputBuffer) { }
    public string GetLastOutput() => string.Empty;
    public string ToAnsi(IOutputBuffer outputBuffer) => outputBuffer.ToString() ?? string.Empty;
    public void Dispose() { }
}

internal sealed class FakeSizeMonitor : ISizeMonitor
{
    public bool InitialSizeReceived => true;
    public int InitialCursorRow => 0;
    public event EventHandler<SizeChangedEventArgs>? SizeChanged;

    public void Initialize(IDriver? driver) { }
    public bool Poll() => false;
    public void RaiseSizeChanged(Size size) =>
        SizeChanged?.Invoke(this, new SizeChangedEventArgs(size));
}

internal sealed class FakeComponentFactory(FakeOutput output, AnsiInput input) : ComponentFactoryImpl<char>
{
    public override string GetDriverName() => "ansi";
    public override IOutput CreateOutput() => output;
    public override IInput<char> CreateInput() => input;
    public override IInputProcessor CreateInputProcessor(
        ConcurrentQueue<char> inputQueue, ITimeProvider? timeProvider) =>
        new AnsiInputProcessor(inputQueue, timeProvider!);

    public override ISizeMonitor CreateSizeMonitor(IOutput output, IOutputBuffer outputBuffer) =>
        new FakeSizeMonitor();
}

internal static class FakeDriver
{
    private static readonly object Gate = new();

    private static FakeOutput? _output;
    private static AnsiInput? _input;

    public static FakeOutput Output => _output ?? throw new InvalidOperationException("Driver não inicializado.");
    public static AnsiInput Input => _input ?? throw new InvalidOperationException("Driver não inicializado.");

    public static IApplication CreateInitialized(int width = 80, int height = 24)
    {
        lock (Gate)
        {
            if (_output is null)
            {
                _output = new FakeOutput();
                _input = new AnsiInput();
                DriverRegistry.Register(new DriverRegistry.DriverDescriptor(
                    "ansi", "Fake ANSI", "Driver fake para testes de layout",
                    [PlatformID.Win32NT, PlatformID.Unix],
                    () => new FakeComponentFactory(_output!, _input!)));
            }
        }

        _output.SetSize(width, height);
        var app = Application.Create();
        app.Init("ansi");
        app.Screen = new Rectangle(0, 0, width, height);
        return app;
    }
}