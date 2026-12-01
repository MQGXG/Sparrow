using Sparrow.Plugin.Sdk;
using Sparrow.Plugin.Sdk.Payloads;

namespace Sparrow.Plugin.Ocr;

/// <summary>
/// 公式识别模型的安装入口：在工具台点一次，下载约 120 MB 的模型。
///
/// 单独做成工具而不是让 <see cref="FormulaTool"/> 自动下载，是因为
/// 「识别一张图」应当是秒级操作；120 MB 的下载要用户明确点、能看到进度、
/// 能取消，失败时也能重试。
/// </summary>
public sealed class FormulaModelTool : ITool
{
    public ToolDescriptor Descriptor { get; } = new()
    {
        Id = "sparrow.ocr.formulaModel",
        Name = "公式识别模型",
        Category = "ocr",
        Description = "下载约 120 MB 的公式识别模型；装好后截图可以直接识别公式",
        Keywords = ["formula", "model", "公式", "模型", "下载", "latex"],
        Accepts = InputShape.None,
        Produces = OutputShape.Text,
        Requires = PlatformCapability.Network,
        // 设置页的公式模型管理按能力认这个工具（ToolCapabilities.FormulaModelDownload）。
        Capabilities = [ToolCapabilities.FormulaModelDownload],
        Order = 27,
        IsHeavy = true
    };

    public async Task<ToolResult> ExecuteAsync(ToolContext context, CancellationToken cancellationToken)
    {
        if (context.Host is null)
            return ToolResult.Failed("宿主未注入能力，无法下载公式模型");

        if (FormulaModelInstaller.IsInstalled())
            return ToolResult.Ok(new TextPayload("公式识别模型已安装，可以直接在截图里识别公式。"));

        var error = await FormulaModelInstaller.InstallAsync(
            context.Host, context.Progress, cancellationToken);

        if (error is not null)
            return ToolResult.Failed(error);

        return ToolResult.Ok(new TextPayload("公式识别模型已安装，之后可以离线识别公式。"));
    }
}
