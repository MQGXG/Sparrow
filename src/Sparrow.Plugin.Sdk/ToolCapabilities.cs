namespace Sparrow.Plugin.Sdk;

/// <summary>
/// 能力标记常量：宿主里的功能入口按能力认工具，不按 ID 认。
/// 契约双方（宿主 + 插件）都只引用这里的常量，字符串字面量不外散——
/// 宿主写死工具 ID 会让插件化退化成内置（PluginBoundaryTests 守着这条线）。
/// </summary>
public static class ToolCapabilities
{
    /// <summary>把一张公式图片识别成 LaTeX（返回 FormulaPayload），供截图窗口的公式入口调用。</summary>
    public const string FormulaRecognition = "formula-recognition";

    /// <summary>安装 / 校验公式识别模型（约 120 MB，可重入），供设置页的模型管理调用。</summary>
    public const string FormulaModelDownload = "formula-model-download";
}
