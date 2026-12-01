using System.Text.Json;
using Microsoft.Extensions.Logging;
using Sparrow.Plugin.Sdk;
using Sparrow.Plugin.Sdk.Inputs;
using Sparrow.Plugin.Sdk.Payloads;

namespace Sparrow.Plugin.Ocr;

/// <summary>
/// 公式识别工具：把一张公式图交给 worker 的 <c>--mode formula</c>，
/// 返回规范化后的 LaTeX 与置信度。
///
/// 与 OCR 工具共用同一个 worker 进程池，但 mode 不同，会话按
/// <c>worker|language|mode</c> 分开复用，不会把 Paddle 的模型一起加载进来。
///
/// 一次只接收一张图：公式通常是框选出来的单个区域，多张会造成「结果该给谁」的歧义。
/// </summary>
public sealed class FormulaTool : ITool
{
    private readonly WarmWorkerPool _pool;

    public FormulaTool() : this(new ProcessOcrWorkerRunner())
    {
    }

    internal FormulaTool(IOcrWorkerRunner runner, TimeSpan? idleTimeout = null) =>
        _pool = new WarmWorkerPool(runner, idleTimeout);

    public ToolDescriptor Descriptor { get; } = new()
    {
        Id = "sparrow.ocr.formula",
        Name = "公式识别",
        Category = "ocr",
        Description = "把公式图片识别成 LaTeX，可复制或导出",
        Keywords = ["formula", "latex", "math", "公式", "数学", "识别"],
        Accepts = InputShape.Images,
        Produces = OutputShape.Text,
        Requires = PlatformCapability.Ocr,
        // 宿主的截图公式入口按能力认这个工具（ToolCapabilities.FormulaRecognition），
        // 不按 ID 认；这里声明角色，ID 改名不影响宿主。
        Capabilities = [ToolCapabilities.FormulaRecognition],
        // 必须低于 OCR 工具（30）：截图识别按 Order 降序取第一个接受图片的工具，
        // 公式排在前面会把「识别文字」抢走。
        Order = 29,
        IsHeavy = true,
        Parameters =
        [
            OcrParameters.Reuse,
            OcrParameters.ReuseSeconds
        ]
    };

    public async Task<ToolResult> ExecuteAsync(ToolContext context, CancellationToken cancellationToken)
    {
        if (context.Input is not ImageSetInput set)
            return ToolResult.InvalidInput("需要公式图片");

        if (set.Images.Count == 0)
            return ToolResult.InvalidInput("没有可识别的公式");

        if (set.Images.Count > 1)
            return ToolResult.InvalidInput("公式识别一次只处理一张图");

        if (context.Host is null)
            return ToolResult.Failed("宿主未注入能力，无法定位 OCR worker");

        var workerPath = OcrParameters.WorkerPath(context.Host);

        if (!File.Exists(workerPath))
            return ToolResult.Failed($"OCR worker 不存在：{workerPath}");

        var keepWarm =
            context.GetParameter(OcrParameters.ReuseKey, OcrParameters.ReuseAuto)
            != OcrParameters.ReuseOff;
        var reuseIdle = OcrParameters.ResolveReuseIdle(context);

        try
        {
            await using var session = await _pool.AcquireAsync(
                workerPath, "ch", "formula", keepWarm, cancellationToken, reuseIdle);

            var output = await session.RecognizeAsync(set.Images[0].Data, cancellationToken);

            if (OcrOutputComposer.TryReadError(output) is { } error)
                return ToolResult.Failed(error);

            if (!TryReadFormula(output, out var latex, out var score))
                return ToolResult.Failed("公式识别返回的格式无法解析");

            if (string.IsNullOrWhiteSpace(latex))
                return ToolResult.Failed("没有识别出公式");

            // 规范化放在插件侧：宿主拿到的就是 CSharpMath 能直接渲染的写法。
            return ToolResult.Ok(new FormulaPayload(FormulaTidy.Apply(latex), score));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ToolResult.Cancelled();
        }
        catch (OcrWorkerException ex)
        {
            context.Host.Logger.LogError(ex, "公式识别 worker 执行失败");

            // worker 的原始文案只有路径；这里换成用户能照做的一句话。
            return ex.Message.Contains("公式识别模型", StringComparison.Ordinal)
                ? ToolResult.Failed("公式识别模型未安装：在工具台运行「公式识别模型」下载（约 120 MB）。")
                : ToolResult.Failed(ex.Message);
        }
    }

    /// <summary>worker 的公式帧：<c>{ "latex": "...", "score": 0.98 }</c>。</summary>
    private static bool TryReadFormula(string output, out string latex, out float score)
    {
        latex = string.Empty;
        score = 0f;

        try
        {
            using var document = JsonDocument.Parse(output);

            if (!document.RootElement.TryGetProperty("latex", out var value))
                return false;

            latex = value.GetString() ?? string.Empty;
            score = document.RootElement.TryGetProperty("score", out var scoreValue)
                ? scoreValue.GetSingle()
                : 0f;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
