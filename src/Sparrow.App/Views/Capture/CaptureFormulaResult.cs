namespace Sparrow.App.Views.Capture;

/// <summary>
/// 截图公式识别的宿主结果。
/// <see cref="Score"/> 是模型每个 token 概率的几何平均（0…1）；
/// 低于 <see cref="LowConfidence"/> 时窗口提示核对，不判失败。
/// </summary>
public sealed record CaptureFormulaResult(
    string Latex,
    float Score,
    string? Error = null)
{
    /// <summary>低于这个置信度就在窗口里提示「请核对」。</summary>
    public const float LowConfidence = 0.9f;

    public bool Success => Error is null;

    public static CaptureFormulaResult Failed(string error) =>
        new(string.Empty, 0f, error);
}
