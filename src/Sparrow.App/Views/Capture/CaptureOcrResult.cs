using Sparrow.Plugin.Sdk.Payloads;

namespace Sparrow.App.Views.Capture;

/// <summary>
/// 截图 OCR 的请求选项。
/// <see cref="TranslateTarget"/> 为空表示只识别；非空时工具会在结果里附上译文。
/// <see cref="Engine"/> 为空表示沿用工具参数里保存的引擎。
/// </summary>
public sealed record CaptureOcrOptions(
    string? TranslateTarget = null,
    string? Engine = null,
    string? Output = null);

/// <summary>
/// 截图 OCR 的宿主结果。
/// <see cref="Lines"/> 为空表示插件只返回了文本（旧契约），
/// 窗口应关掉并回退到命令面板展示。
/// </summary>
public sealed record CaptureOcrResult(
    string Text,
    IReadOnlyList<OcrTextLine> Lines,
    string? Error = null)
{
    public bool IsFallback => Lines.Count == 0;

    public static CaptureOcrResult Failed(string error) =>
        new(string.Empty, Array.Empty<OcrTextLine>(), error);
}
