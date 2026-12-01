namespace Sparrow.App.Services.Clipboard;

/// <summary>
/// 文本剪贴板访问。
/// 抽成接口的原因：ViewModel 不应该知道剪贴板是 Win32 还是 Avalonia 实现，
/// M1 换 Avalonia 的跨平台剪贴板时只需换一个实现。
/// </summary>
public interface IClipboardAccess
{
    /// <summary>读取文本；剪贴板为空或不是文本时返回 null。</summary>
    string? GetText();

    /// <summary>
    /// 读取剪贴板图片并转成 PNG。没有图片时返回 null。
    /// OCR 这类工具只需要 PNG，所以格式在这里统一，不把 DIB 细节泄漏给上层。
    /// </summary>
    byte[]? GetImagePng();

    /// <summary>写入文本。返回 false 表示剪贴板被占用或系统拒绝。</summary>
    bool SetText(string text);

    /// <summary>
    /// 写回文本并附带原始 HTML / RTF；目标应用优先取富文本，纯文本编辑器仍能取到文字。
    /// 默认实现退化为纯文本，方便测试替身。
    /// </summary>
    bool SetRichText(string text, byte[]? html, byte[]? rtf) => SetText(text);

    /// <summary>
    /// 写入 PNG 图片（内部转 CF_DIB）。返回 false 表示失败。
    /// 图片工具的结果要能「复制走」，与写文本同一条接口约定。
    /// </summary>
    bool SetImagePng(byte[] png);
}
