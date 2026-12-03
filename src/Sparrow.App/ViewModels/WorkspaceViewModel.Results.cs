// WorkspaceViewModel 分部类：复制结果/历史、设置显示、错误与结果清理。
using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using Sparrow.App.History;
using Sparrow.App.Plugins;
using Sparrow.App.Services;
using Sparrow.App.Settings;
using Sparrow.Plugin.Sdk;
using Sparrow.Plugin.Sdk.Inputs;
using Sparrow.Plugin.Sdk.Payloads;

using Sparrow.App.Services.Imaging;

namespace Sparrow.App.ViewModels;

public partial class WorkspaceViewModel
{
    /// <summary>
    /// 当前结果是不是公式（LaTeX）。为 true 时结果区显示「复制格式」下拉框，
    /// 复制时按选中的格式转 LaTeX / Markdown / Word(MathML)。
    /// </summary>
    [ObservableProperty]
    private bool _isFormulaResult;

    /// <summary>公式复制格式下标，与 <see cref="FormulaCopyFormatter.Labels"/> 同序。</summary>
    [ObservableProperty]
    private int _formulaCopyFormatIndex;

    /// <summary>公式复制格式的选项文案（与截图公式窗口同源）。</summary>
    public IReadOnlyList<string> FormulaCopyFormats => FormulaCopyFormatter.Labels;

    /// <summary>点某一段时把左侧轮播切到它对应的图 —— 眼睛和框都跟着走。</summary>
    public void SelectSectionImage(TextSectionViewModel section)
    {
        if (section.SourceIndex >= 0 && section.SourceIndex < InputImages.Count)
            CurrentImageIndex = section.SourceIndex;
    }

    /// <summary>复制一段纯文字（点识别框复制该行用）。</summary>
    public void CopyText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        if (_clipboard.SetText(text))
            _log.Info($"已复制一行：{text.Length} 字");
    }

    /// <summary>复制某一段的识别结果（含译文，如果选了翻译）。</summary>
    public void CopySectionText(TextSectionViewModel section)
    {
        if (string.IsNullOrWhiteSpace(section.Text))
        {
            _log.Warn("这一条没有可复制的文字");
            return;
        }

        if (_clipboard.SetText(section.Text))
            _log.Info($"已复制「{section.Title}」：{section.Text.Length} 字");
    }

    public void CopyResult()
    {
        // 图片结果复制回剪贴板（JPEG/WebP 先转 PNG，写剪贴板只认 PNG）
        if (HasImageResult && ImageResultPng is { Length: > 0 } bytes)
        {
            var png = ImageResultFormat == ImageFormat.Png ? bytes : ImageBytes.ToPng(bytes);
            if (png is null)
            {
                _log.Warn("图片结果转 PNG 失败，无法复制");
                return;
            }

            if (_clipboard.SetImagePng(png))
                _log.Info($"图片结果已复制：{png.Length} 字节");
            else
                _log.Warn("图片结果写入剪贴板失败");

            return;
        }

        if (!string.IsNullOrEmpty(ResultText))
        {
            // 公式结果按结果区选中的格式复制；其余文本照旧原样写剪贴板
            if (!IsFormulaResult)
            {
                _clipboard.SetText(ResultText);
                return;
            }

            var format = (FormulaCopyFormat)Math.Clamp(
                FormulaCopyFormatIndex, 0, FormulaCopyFormatter.Labels.Count - 1);
            var copy = FormulaCopyFormatter.Format(ResultText, format);

            if (!_clipboard.SetText(copy.Text))
            {
                _log.Warn("公式结果写入剪贴板失败");
                return;
            }

            // Word 模式回退时说明原因，否则用户只会觉得「复制 Word 时灵时不灵」
            ResultNotice = copy.FellBack ? FormulaCopyFormatter.WordFallbackNotice : null;
            _log.Info($"已复制公式结果（{FormulaCopyFormatter.ButtonLabel(format)}）");
        }
    }

    public void ClearHistory()
    {
        _history.Clear();
        _allHistory.Clear();
        RecentTools.Clear();
        OnPropertyChanged(nameof(HasRecentTools));
    }

    public void ShowSettings() => IsSettingsVisible = true;

    public void HideSettings() => IsSettingsVisible = false;

    private void ShowError(string message)
    {
        ClearSvgResult();
        HasImageResult = false;
        ImageResultPng = null;
        ClearStructuredResults();
        ResultNotice = null;
        IsFormulaResult = false;
        ErrorText = message;
        HasError = true;
        HasResult = false;
        ResultText = null;
    }

    private void ClearResult()
    {
        ClearSvgResult();
        HasImageResult = false;
        ImageResultPng = null;
        ClearStructuredResults();
        ResultNotice = null;
        IsFormulaResult = false;
        ResultText = null;
        ErrorText = null;
        HasResult = false;
        HasError = false;

        ResultSections.Clear();
        HasSections = false;
        ShowAllSections = false;
    }

    private void ClearSvgResult()
    {
        SvgSource = null;
        SvgPreviewPng = null;
        SvgPreviewError = null;
        ShowSvgSource = false;
    }
}
