namespace Sparrow.Ocr.Worker;

/// <summary>
/// worker 的 stdout JSON 协议：纯文本 + 每个文本块的结构化信息。
///
/// 与 plugins/sparrow.plugin.ocr/OcrWorkerResult.cs 一一对应。
/// 两边必须同步修改——属性名由 CamelCase 策略生成，
/// 改了顺序或名字，插件侧就会解析失败。
/// </summary>
internal sealed record OcrResultDto(string Text, OcrRegionDto[] Regions);

/// <summary>单帧失败时返回的错误行；批量场景下 worker 会继续处理后续帧。</summary>
internal sealed record OcrWorkerErrorDto(string Error);

/// <summary>表格模式（--mode table）的输出：一整张表 HTML。</summary>
internal sealed record TableResultDto(string Html);

/// <summary>
/// 公式模式（--mode formula）：LaTeX + 置信度（0…1，每个 token 概率的几何平均）。
/// 置信度低时界面提示「请核对」，不直接判失败。
/// </summary>
internal sealed record FormulaResultDto(string Latex, float Score);

/// <summary>一个文本块及其包围盒（图片物理像素坐标）。</summary>
internal sealed record OcrRegionDto(
    string Text,
    int X,
    int Y,
    int Width,
    int Height,
    float Score);
