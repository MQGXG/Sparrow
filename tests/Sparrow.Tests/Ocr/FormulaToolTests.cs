using Shouldly;
using Sparrow.App;
using Sparrow.App.Plugins;
using Sparrow.Plugin.Ocr;
using Sparrow.Plugin.Sdk;
using Sparrow.Plugin.Sdk.Inputs;
using Sparrow.Plugin.Sdk.Payloads;
using Xunit;

namespace Sparrow.Tests.Ocr;

/// <summary>
/// 公式识别工具：输入校验、worker 会话、结果解析与规范化。
/// 用假 runner 驱动，不启动真实进程。
/// </summary>
public sealed class FormulaToolTests
{
    [Fact]
    public void Descriptor声明公式识别能力()
    {
        // 宿主的截图公式入口按 ToolCapabilities.FormulaRecognition 认这个工具；
        // 声明丢了入口就静默失效，所以用测试钉住。
        new FormulaTool(new FakeRunner([])).Descriptor.Capabilities
            .ShouldContain(ToolCapabilities.FormulaRecognition);
    }

    [Fact]
    public async Task 非图片输入_返回InvalidInput()
    {
        var result = await new FormulaTool(new FakeRunner([])).ExecuteAsync(
            new ToolContext { Input = new TextInput("not an image"), Host = NullToolHost.Instance },
            CancellationToken.None);

        result.Success.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(ToolErrorKind.InvalidInput);
    }

    [Fact]
    public async Task 空图片集_返回InvalidInput()
    {
        var result = await new FormulaTool(new FakeRunner([])).ExecuteAsync(
            new ToolContext { Input = new ImageSetInput([]), Host = NullToolHost.Instance },
            CancellationToken.None);

        result.Success.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(ToolErrorKind.InvalidInput);
    }

    [Fact]
    public async Task 多张图_返回InvalidInput()
    {
        var result = await new FormulaTool(new FakeRunner([])).ExecuteAsync(
            new ToolContext
            {
                Input = new ImageSetInput([Image(), Image()]),
                Host = NullToolHost.Instance
            },
            CancellationToken.None);

        result.Success.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(ToolErrorKind.InvalidInput);
        result.Error.Message.ShouldContain("一张");
    }

    [Fact]
    public async Task 没有宿主_返回Failed而不是抛异常()
    {
        var result = await new FormulaTool(new FakeRunner([])).ExecuteAsync(
            new ToolContext { Input = new ImageSetInput([Image()]) },
            CancellationToken.None);

        result.Success.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(ToolErrorKind.Execution);
    }

    [Fact]
    public async Task worker不存在_返回Failed且带上路径()
    {
        var host = new ToolHost("sparrow.plugin.ocr", Path.GetTempPath(), new NullLog());

        var result = await new FormulaTool(new FakeRunner([])).ExecuteAsync(
            new ToolContext { Input = new ImageSetInput([Image()]), Host = host },
            CancellationToken.None);

        result.Success.ShouldBeFalse();
        result.Error!.Message.ShouldContain("worker");
    }

    [Fact]
    public async Task 识别成功_返回规范化后的LaTeX和置信度()
    {
        var runner = new FakeRunner(
        [
            """{"latex":"\\root 3 \\of { x + 1 }","score":0.928}"""
        ]);

        var result = await new FormulaTool(runner).ExecuteAsync(
            new ToolContext { Input = new ImageSetInput([Image()]), Host = WorkerHost() },
            CancellationToken.None);

        result.Success.ShouldBeTrue(result.Error?.Message);

        var payload = result.Payload.ShouldBeOfType<FormulaPayload>();
        payload.Latex.ShouldBe(@"\sqrt[3]{ x + 1 }");
        payload.Score.ShouldBe(0.928f, 0.001f);
        runner.LastMode.ShouldBe("formula");
    }

    [Fact]
    public async Task worker错误帧_转成Failed()
    {
        var runner = new FakeRunner(["""{"error":"公式识别模型未安装"}"""]);

        var result = await new FormulaTool(runner).ExecuteAsync(
            new ToolContext { Input = new ImageSetInput([Image()]), Host = WorkerHost() },
            CancellationToken.None);

        result.Success.ShouldBeFalse();
        result.Error!.Message.ShouldContain("模型未安装");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"latex":""}""")]
    [InlineData("""{"latex":"   ","score":0.5}""")]
    public async Task 结果不可用_返回Failed(string output)
    {
        var runner = new FakeRunner([output]);

        var result = await new FormulaTool(runner).ExecuteAsync(
            new ToolContext { Input = new ImageSetInput([Image()]), Host = WorkerHost() },
            CancellationToken.None);

        result.Success.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(ToolErrorKind.Execution);
    }

    [Fact]
    public void Order低于OCR工具_不抢截图识别()
    {
        // 截图识别按 Order 降序取第一个接受图片的工具；公式必须排在 OCR 后面，
        // 否则用户点「识别文字」会跑到公式模型上。
        var formula = new FormulaTool().Descriptor;
        var ocr = new OcrImageTool().Descriptor;

        formula.Order.ShouldBeLessThan(ocr.Order);
    }

    private static ImageInput Image() =>
        new(new byte[] { 1, 2, 3 }, ImageFormat.Png) { Name = "formula.png" };

    /// <summary>只校验 worker 是否存在的假宿主目录。</summary>
    private static ToolHost WorkerHost()
    {
        var root = Path.Combine(Path.GetTempPath(), "sparrow-tests", Guid.NewGuid().ToString("N"));
        var worker = Path.Combine(root, "worker");
        Directory.CreateDirectory(worker);
        File.WriteAllBytes(Path.Combine(worker, "Sparrow.Ocr.Worker.exe"), [0]);
        return new ToolHost("sparrow.plugin.ocr", root, new NullLog());
    }

    private sealed class NullLog : IAppLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    private sealed class FakeRunner : IOcrWorkerRunner
    {
        private readonly FakeSession _session;

        public FakeRunner(IEnumerable<string> outputs) => _session = new FakeSession(outputs);

        public string? LastMode { get; private set; }

        public Task<IOcrWorkerSession> StartAsync(
            string workerPath,
            string language,
            string mode,
            CancellationToken cancellationToken)
        {
            LastMode = mode;
            return Task.FromResult<IOcrWorkerSession>(_session);
        }
    }

    private sealed class FakeSession : IOcrWorkerSession
    {
        private readonly Queue<string> _outputs;

        public FakeSession(IEnumerable<string> outputs) =>
            _outputs = new Queue<string>(outputs);

        public Task<string> RecognizeAsync(ReadOnlyMemory<byte> image, CancellationToken cancellationToken) =>
            Task.FromResult(_outputs.Count > 0 ? _outputs.Dequeue() : string.Empty);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
