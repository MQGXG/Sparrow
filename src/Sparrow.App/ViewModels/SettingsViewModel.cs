using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sparrow.App.Plugins;
using Sparrow.App.Services;
using Sparrow.App.Services.LanShare;
using Sparrow.App.Services.Updates;
using Sparrow.App.Settings;
using Sparrow.App.Shell;
using Sparrow.Plugin.Sdk;
using Sparrow.Plugin.Sdk.Inputs;

using Sparrow.App.Services.Ai;
using Sparrow.App.Services.Capture;
using Sparrow.App.Services.Clipboard;
using Sparrow.App.Services.Files;
using Sparrow.App.Services.Hotkeys;
using Sparrow.App.Services.LocalModels;
using Sparrow.App.Services.Tools;

using Sparrow.App.Models;

namespace Sparrow.App.ViewModels;

/// <summary>
/// 设置页：插件管理 + 模型 + 热键 + 开机自启。
///
/// 工具自己的参数不在这里——它们在工具的参数区。
/// </summary>
public partial class SettingsViewModel : ObservableObject, IClipboardExclusionStore
{
    private readonly ToolCatalog _catalog;
    private readonly SettingsStore _store;
    private readonly StartupService _startup;
    private readonly AiClient? _ai;
    private readonly AiSecretStore? _secrets;
    private readonly ILocalModels? _localModels;
    private readonly IFileIndex? _fileIndex;
    private readonly IReadOnlyList<string> _defaultTrayToolIds;
    private AppSettings _settings;

    private bool _initializingIndexDrives = true;

    public SettingsViewModel(
        ToolCatalog catalog,
        SettingsStore store,
        StartupService startup,
        AppSettings settings,
        AiClient? ai = null,
        AiSecretStore? secrets = null,
        ILocalModels? localModels = null,
        IFileIndex? fileIndex = null,
        IReadOnlyList<string>? defaultTrayToolIds = null)
    {
        _catalog = catalog;
        _store = store;
        _startup = startup;
        _settings = settings;
        _defaultTrayToolIds = defaultTrayToolIds ?? [];
        _appearance = ThemeService.Normalize(settings.Appearance);
        _ai = ai;
        _secrets = secrets;
        _localModels = localModels;
        _fileIndex = fileIndex;

        _searchHotkey = settings.SearchHotkey;
        _fileSearchHotkey = settings.FileSearchHotkey;
        _captureHotkey = settings.CaptureHotkey;
        _recordHotkey = settings.RecordHotkey;
        _presenterHotkey = settings.PresenterHotkey;
        _presenterResumeHotkey = settings.PresenterResumeHotkey;
        _clipboardPanelHotkey = settings.ClipboardPanelHotkey;
        _captureRecognizeKey = settings.CaptureRecognizeKey;
        _captureTranslateKey = settings.CaptureTranslateKey;
        _captureCopyKey = settings.CaptureCopyKey;
        _captureSaveKey = settings.CaptureSaveKey;
        _capturePinKey = settings.CapturePinKey;
        _captureScrollKey = settings.CaptureScrollKey;
        _captureColorKey = settings.CaptureColorKey;
        _captureOcrBoxKey = settings.CaptureOcrBoxKey;
        _selectedCaptureElementApi = CaptureElementApiOptions
            .FirstOrDefault(option => option.Key == settings.CaptureElementApi)
            ?? CaptureElementApiOptions[0];
        _selectedCaptureApi = CaptureApiOptions
            .FirstOrDefault(option => option.Key == settings.CaptureApi)
            ?? CaptureApiOptions[0];
        _captureShowCursor = settings.CaptureShowCursor;
        _captureUiInScroll = settings.CaptureUiInScroll;
        _doubleCtrlSearchEnabled = settings.DoubleCtrlSearchEnabled;
        _trimMemoryWhenIdle = settings.TrimMemoryWhenIdle;
        _allowPluginNetwork = settings.AllowPluginNetwork;

        // 文件索引盘：空表示自动选择所有固定盘
        foreach (var drive in MftFileIndex.DiscoverDrives())
        {
            var selected = settings.IndexedDrives.Length == 0
                || settings.IndexedDrives.Contains(drive, StringComparer.OrdinalIgnoreCase);

            IndexDriveOptions.Add(new IndexDriveOptionViewModel(
                drive,
                FormatDriveLabel(drive),
                selected,
                SaveIndexedDrives));
        }

        _initializingIndexDrives = false;
        _captureRestoreColors = settings.CaptureRestoreColors;

        _selectionBorderColor = SelectionBorderColorOptions
            .FirstOrDefault(option => option.Key == settings.SelectionBorderColor)
            ?? SelectionBorderColorOptions[0];
        _dataDirectory = settings.DataDirectory;
        _modelDirectory = settings.ModelDirectory;
        _recordDirectory = settings.RecordDirectory;
        _componentsDirectory = settings.ComponentsDirectory;
        _startWithWindows = startup.IsEnabled;
        _historyMaxEntries = settings.HistoryMaxEntries;
        _historyRetentionDays = settings.HistoryRetentionDays;
        _clipboardHistoryEnabled = settings.ClipboardHistoryEnabled;
        _clipboardWinVEnabled = settings.ClipboardWinVEnabled;
        _clipboardRetentionDays = settings.ClipboardHistoryRetentionDays;
        _clipboardMaxMb = Math.Max(0, settings.ClipboardHistoryMaxBytes / (1024 * 1024));

        _selectedAiProvider = AiProviders.Find(settings.AiProvider) ?? AiProviders.All[^1];
        _aiEnabled = settings.AiEnabled;
        _aiBaseUrl = settings.AiBaseUrl;
        _aiModel = settings.AiModel;
        _aiTemperature = settings.AiTemperature;
        _aiMaxTokens = settings.AiMaxTokens;
        _localModelMirror = settings.LocalModelMirror;
        _updateFeedUrl = settings.UpdateFeedUrl;

        ReloadLocalModels();
        RefreshFormulaModel();
        Reload();
    }

    private bool _toolHotkeysLoaded;

    public IReadOnlyList<AiProviderPreset> AiProviderOptions => AiProviders.All;

    /// <summary>历史保留策略变化时通知宿主，让存储立即清理一次。</summary>
    public event Action<int, int>? HistoryRetentionChanged;

    /// <summary>剪贴板历史开关变化时通知宿主，让监听立即暂停 / 恢复。</summary>
    public event Action<bool>? ClipboardHistoryEnabledChanged;

    /// <summary>Win+V 接管开关变化时通知宿主，立即安装 / 卸载低级键盘钩子。</summary>
    public event Action<bool>? ClipboardWinVEnabledChanged;

    /// <summary>剪贴板保留策略变化时通知宿主，让存储立即清理一次。</summary>
    public event Action<int, long>? ClipboardRetentionChanged;

    /// <summary>「不记录」名单变化时通知监听器。</summary>
    public event Action<IReadOnlyList<string>>? ClipboardExclusionsChanged;

    /// <summary>外观三态变化时通知宿主即时换肤（设置页与顶栏快捷按钮共用）。</summary>
    public event Action<string>? AppearanceChanged;

    /// <summary>双击 Ctrl 文件搜索开关变化时通知宿主，立即安装/卸载全局钩子。</summary>
    public event Action<bool>? DoubleCtrlSearchEnabledChanged;

    /// <summary>更新包已下载、更新助手已启动：宿主应立即退出，让安装器替换文件。</summary>
    public event Action? UpdateReadyToInstall;

    private string _appearance;

    /// <summary>system / light / dark；写入即持久化并通知宿主。</summary>
    public string Appearance
    {
        get => _appearance;
        set
        {
            var next = ThemeService.Normalize(value);
            if (!SetProperty(ref _appearance, next))
                return;

            _settings = _settings with { Appearance = next };
            _store.Save(_settings);
            OnPropertyChanged(nameof(IsSystemAppearance));
            OnPropertyChanged(nameof(IsLightAppearance));
            OnPropertyChanged(nameof(IsDarkAppearance));
            AppearanceChanged?.Invoke(next);
        }
    }

    public bool IsSystemAppearance => _appearance == ThemeService.System;
    public bool IsLightAppearance => _appearance == ThemeService.Light;
    public bool IsDarkAppearance => _appearance == ThemeService.Dark;

    /// <summary>顶栏快捷按钮：在当前观感的深 / 浅之间互切。</summary>
    public void ToggleDarkLight() =>
        Appearance = ThemeService.Toggle(_appearance, Application.Current?.ActualThemeVariant);

    /// <summary>托盘菜单被修改后通知宿主重建菜单。</summary>
    public event Action<IReadOnlyList<TrayMenuItemConfig>>? TrayMenuChanged;

    /// <summary>该工具是否已固定到托盘。</summary>
    public bool IsToolPinnedToTray(string toolId) =>
        _settings.TrayMenu.Any(item =>
            string.Equals(item.Tool?.Trim(), toolId, StringComparison.Ordinal));

    /// <summary>
    /// 固定 / 取消固定一个工具。写入 settings.json 并通知宿主重建托盘菜单。
    /// 新条目插在第一条分隔线之前，保持「工具项在上、退出在下」。
    /// </summary>
    public void SetToolPinnedToTray(string toolId, bool pinned)
    {
        var id = toolId.Trim();
        if (id.Length == 0)
            return;

        var menu = _settings.TrayMenu.ToList();
        var index = menu.FindIndex(item =>
            string.Equals(item.Tool?.Trim(), id, StringComparison.Ordinal));

        if (pinned && index < 0)
        {
            menu.Insert(InsertBeforeFirstSeparator(menu), new TrayMenuItemConfig { Tool = id });
        }
        else if (!pinned && index >= 0)
        {
            menu.RemoveAt(index);
        }
        else
        {
            return;
        }

        SaveTrayMenu(menu);
    }

    // ---------- 托盘菜单编辑 ----------

    /// <summary>宿主动作的可选清单；顺序就是默认菜单顺序。</summary>
    private static readonly (string Action, string Label)[] TrayActions =
    [
        ("palette", "搜索工具"),
        ("filesearch", "文件搜索"),
        ("clipboard", "剪贴板面板"),
        ("capture", "截图识别"),
        ("record", "屏幕录制"),
        ("lanshare", "局域网互传"),
        ("workspace", "工作区"),
        ("unpinall", "取消全部置顶"),
        ("exit", "退出")
    ];

    public ObservableCollection<TrayMenuRowViewModel> TrayMenuRows { get; } = [];

    public ObservableCollection<TrayMenuOptionViewModel> TrayMenuOptions { get; } = [];

    [ObservableProperty]
    private TrayMenuOptionViewModel? _selectedTrayOption;

    /// <summary>重建托盘编辑列表：当前条目 + 还能添加的动作 / 工具。</summary>
    public void ReloadTrayMenu()
    {
        var entries = _catalog.GetRegistry().Search(null, int.MaxValue);

        var names = entries.ToDictionary(
            entry => entry.Descriptor.Id,
            entry => entry.Descriptor.Name,
            StringComparer.Ordinal);

        var menu = _settings.TrayMenu;
        TrayMenuRows.Clear();

        for (var index = 0; index < menu.Count; index++)
            TrayMenuRows.Add(DescribeTrayRow(index, menu[index], names));

        TrayMenuOptions.Clear();

        foreach (var action in TrayActions)
        {
            if (menu.Any(item => string.Equals(item.Action, action.Action, StringComparison.Ordinal)))
                continue;

            TrayMenuOptions.Add(new TrayMenuOptionViewModel(action.Label, action.Action, null));
        }

        foreach (var entry in entries)
        {
            // 文件类工具没有无头输入来源，固定进托盘只会执行失败
            if (entry.Descriptor.Accepts == InputShape.Files)
                continue;

            if (menu.Any(item => string.Equals(item.Tool?.Trim(), entry.Descriptor.Id, StringComparison.Ordinal)))
                continue;

            TrayMenuOptions.Add(new TrayMenuOptionViewModel(
                entry.Descriptor.Name,
                null,
                entry.Descriptor.Id));
        }

        SelectedTrayOption = TrayMenuOptions.FirstOrDefault();
    }

    /// <summary>上移 / 下移一行；delta 为 -1 或 +1。</summary>
    public void MoveTrayRow(TrayMenuRowViewModel row, int delta)
    {
        var menu = _settings.TrayMenu.ToList();
        var target = row.Position + delta;

        if (row.Position < 0 || row.Position >= menu.Count
            || target < 0 || target >= menu.Count)
        {
            return;
        }

        (menu[row.Position], menu[target]) = (menu[target], menu[row.Position]);
        SaveTrayMenu(menu);
    }

    public void RemoveTrayRow(TrayMenuRowViewModel row)
    {
        var menu = _settings.TrayMenu.ToList();

        if (row.Position < 0 || row.Position >= menu.Count)
            return;

        menu.RemoveAt(row.Position);
        SaveTrayMenu(menu);
    }

    /// <summary>把下拉里选中的动作 / 工具加到第一条分隔线之前。</summary>
    public void AddTrayOption()
    {
        if (SelectedTrayOption is not { } option)
            return;

        var item = option.Action is not null
            ? new TrayMenuItemConfig { Action = option.Action }
            : new TrayMenuItemConfig { Tool = option.Tool };

        var menu = _settings.TrayMenu.ToList();
        menu.Insert(InsertBeforeFirstSeparator(menu), item);
        SaveTrayMenu(menu);
    }

    /// <summary>分隔线插在「退出」之前；没有退出项时追加到末尾。</summary>
    public void AddTraySeparator()
    {
        var menu = _settings.TrayMenu.ToList();
        var exitIndex = menu.FindLastIndex(item =>
            string.Equals(item.Action?.Trim(), "exit", StringComparison.OrdinalIgnoreCase));

        menu.Insert(exitIndex < 0 ? menu.Count : exitIndex, new TrayMenuItemConfig { Separator = true });
        SaveTrayMenu(menu);
    }

    /// <summary>恢复内置默认菜单（含插件声明默认固定进托盘的工具）。</summary>
    public void ResetTrayMenu() =>
        SaveTrayMenu(TrayMenuPlanner.BuildDefaultConfig(_defaultTrayToolIds));

    private static int InsertBeforeFirstSeparator(List<TrayMenuItemConfig> menu)
    {
        var index = menu.FindIndex(item => item.Separator);
        return index < 0 ? menu.Count : index;
    }

    private static TrayMenuRowViewModel DescribeTrayRow(
        int position,
        TrayMenuItemConfig item,
        IReadOnlyDictionary<string, string> toolNames)
    {
        if (item.Separator)
            return new TrayMenuRowViewModel(position, "分隔线", true);

        if (!string.IsNullOrWhiteSpace(item.Action))
        {
            var action = item.Action.Trim();
            var label = item.Label?.Trim();
            if (string.IsNullOrEmpty(label))
            {
                label = TrayActions
                    .FirstOrDefault(option => string.Equals(option.Action, action, StringComparison.OrdinalIgnoreCase))
                    .Label;
            }

            return new TrayMenuRowViewModel(position, label ?? action, false);
        }

        var toolId = item.Tool?.Trim() ?? string.Empty;
        var toolLabel = item.Label?.Trim();
        if (string.IsNullOrEmpty(toolLabel))
            toolLabel = toolNames.TryGetValue(toolId, out var name) ? name : toolId;

        return new TrayMenuRowViewModel(position, toolLabel, false);
    }

    private void SaveTrayMenu(List<TrayMenuItemConfig> menu)
    {
        _settings = _settings with { TrayMenu = menu, TrayMenuCustomized = true };
        _store.Save(_settings);
        ReloadTrayMenu();
        TrayMenuChanged?.Invoke(menu);
    }

    /// <summary>剪贴板保留天数；0 = 永久。</summary>
    [ObservableProperty]
    private int _clipboardRetentionDays;

    /// <summary>剪贴板总容量上限（MB）。</summary>
    [ObservableProperty]
    private long _clipboardMaxMb;

    /// <summary>剪贴板页通过这个接口改排除名单。</summary>
    public IReadOnlyList<string> ExcludedApps => _settings.ClipboardExcludedApps;

    public void SaveExcludedApps(IReadOnlyList<string> apps)
    {
        var next = new List<string>(apps);

        if (next.SequenceEqual(_settings.ClipboardExcludedApps, StringComparer.OrdinalIgnoreCase))
            return;

        _settings = _settings with { ClipboardExcludedApps = next };
        _store.Save(_settings);
        ClipboardExclusionsChanged?.Invoke(next);
    }

    /// <summary>截图 OCR 的识别框模式；工具栏切换后立即落盘。</summary>
    public OcrBoxMode CaptureOcrBoxMode => OcrBoxModes.Parse(_settings.CaptureOcrBoxMode);

    public void SetCaptureOcrBoxMode(string mode)
    {
        if (string.Equals(_settings.CaptureOcrBoxMode, mode, StringComparison.Ordinal))
            return;

        _settings = _settings with { CaptureOcrBoxMode = mode };
        _store.Save(_settings);
    }

    public ObservableCollection<PluginItemViewModel> Plugins { get; } = [];

    /// <summary>离线模型清单；宿主没注入时为空（测试或精简宿主）。</summary>
    public ObservableCollection<LocalModelItemViewModel> LocalModels { get; } = [];

    public bool HasLocalModels => LocalModels.Count > 0;

    /// <summary>公式识别模型（Pix2Text MFR 1.5，约 120 MB）是否已装。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormulaModelActionText))]
    [NotifyPropertyChangedFor(nameof(CanDownloadFormulaModel))]
    private bool _formulaModelInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownloadFormulaModel))]
    private bool _formulaModelBusy;

    [ObservableProperty]
    private string _formulaModelStatusText = string.Empty;

    /// <summary>按钮文字：未装时「下载」，装好后变「已安装」。</summary>
    public string FormulaModelActionText => FormulaModelInstalled ? "已安装" : "下载";

    public bool CanDownloadFormulaModel =>
        !FormulaModelInstalled && !FormulaModelBusy && AllowPluginNetwork;

    /// <summary>
    /// 下载公式识别模型。走声明了 <c>ToolCapabilities.FormulaModelDownload</c> 的工具
    /// （OCR 插件提供），宿主只负责触发与显示进度，下载/校验/落盘都在插件里。
    /// </summary>
    [RelayCommand]
    private async Task DownloadFormulaModelAsync()
    {
        if (!CanDownloadFormulaModel)
            return;

        // 按能力标记查找，不写死插件 ID：宿主不该知道「sparrow.ocr」这个名字，
        // 换成别的 OCR 插件或版本同样能接上（边界测试守着这条线）。
        var entry = _catalog.GetRegistry()
            .FindByCapability(ToolCapabilities.FormulaModelDownload);

        if (entry is null)
        {
            FormulaModelStatusText = "没有公式模型工具：OCR 插件需要 0.4 以上";
            return;
        }

        if (!entry.IsAvailable)
        {
            FormulaModelStatusText = entry.UnavailableReason ?? "当前环境不支持公式模型下载";
            return;
        }

        FormulaModelBusy = true;
        FormulaModelStatusText = "下载中…";

        try
        {
            var progress = new Progress<ToolProgress>(status =>
                FormulaModelStatusText = status.Message ?? "下载中…");

            var result = await ToolRunner.ExecuteAsync(entry.Tool, new ToolContext
            {
                Input = new EmptyInput(),
                Source = ToolSource.Manual,
                Host = entry.Host,
                Progress = progress
            });

            if (!result.Success)
            {
                FormulaModelStatusText = result.Error?.Message ?? "下载失败";
                return;
            }

            RefreshFormulaModel();
        }
        finally
        {
            FormulaModelBusy = false;
        }
    }

    /// <summary>按目录里的三个文件判断是否装好；不读哈希，避免每次开设置都算 120 MB。</summary>
    /// <param name="folder">模型目录；默认组件目录，测试可传临时目录。</param>
    internal void RefreshFormulaModel(string? folder = null)
    {
        folder ??= Path.Combine(SparrowPaths.Components, "formula-mfr-1.5");

        FormulaModelInstalled =
            File.Exists(Path.Combine(folder, "encoder_model.onnx"))
            && File.Exists(Path.Combine(folder, "decoder_model.onnx"))
            && File.Exists(Path.Combine(folder, "tokenizer.json"));

        FormulaModelStatusText = FormulaModelInstalled
            ? "已安装（约 120 MB）：在截图里按 Shift+F 或「更多识别 → 公式」"
            : AllowPluginNetwork
                ? "未安装：约 120 MB，下载后可离线识别截图里的公式"
                : "未安装：约 120 MB。需要先打开下方「允许插件联网」，下载走宿主代理。";
    }

    /// <summary>设置页「模型」分段的离线模型列表。</summary>
    private void ReloadLocalModels()
    {
        LocalModels.Clear();

        if (_localModels is null)
            return;

        foreach (var info in _localModels.All)
        {
            LocalModels.Add(new LocalModelItemViewModel(
                info,
                _localModels,
                message => StatusMessage = message));
        }

        OnPropertyChanged(nameof(HasLocalModels));
    }

    /// <summary>工具热键编辑行：工具全集 + 已配置的热键。空文本 = 不绑定。</summary>
    public ObservableCollection<ToolHotkeyRowViewModel> ToolHotkeys { get; } = [];

    public bool HasToolHotkeys => ToolHotkeys.Count > 0;

    public string VersionText { get; } =
        typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    [ObservableProperty]
    private string _searchHotkey = "Ctrl+Alt+S";

    /// <summary>本机文件搜索热键；空字符串表示不绑定（只保留双击 Ctrl）。</summary>
    [ObservableProperty]
    private string _fileSearchHotkey = "Ctrl+Alt+F";

    [ObservableProperty]
    private string _captureHotkey = "Ctrl+Alt+C";

    [ObservableProperty]
    private string _recordHotkey = "Ctrl+Alt+Shift+R";

    /// <summary>演示白板开/关热键；空字符串表示不绑定（只留托盘入口）。</summary>
    [ObservableProperty]
    private string _presenterHotkey = "Ctrl+Alt+W";

    /// <summary>演示白板穿透模式下切回绘制的热键；空字符串表示不绑定。</summary>
    [ObservableProperty]
    private string _presenterResumeHotkey = "Ctrl+Alt+D";

    /// <summary>截图窗口内的动作键；空字符串表示禁用该快捷键。</summary>
    [ObservableProperty]
    private string _captureRecognizeKey = "R";

    [ObservableProperty]
    private string _captureTranslateKey = "T";

    [ObservableProperty]
    private string _captureCopyKey = "C";

    [ObservableProperty]
    private string _captureSaveKey = "S";

    [ObservableProperty]
    private string _capturePinKey = "P";

    [ObservableProperty]
    private string _captureScrollKey = "G";

    [ObservableProperty]
    private string _captureColorKey = "I";

    [ObservableProperty]
    private string _captureOcrBoxKey = "B";

    /// <summary>窗口元素 API：auto（UIA 优先 + MSAA 兜底）/ uia / msaa。</summary>
    [ObservableProperty]
    private SettingsChoiceOption _selectedCaptureElementApi = null!;

    public IReadOnlyList<SettingsChoiceOption> CaptureElementApiOptions { get; } =
    [
        new("auto", "自动（UI Automation，推荐）"),
        new("uia", "仅 UI Automation"),
        new("msaa", "仅 MSAA（旧应用）")
    ];

    partial void OnSelectedCaptureElementApiChanged(SettingsChoiceOption value)
    {
        _settings = _settings with { CaptureElementApi = value.Key };
        _store.Save(_settings);
        StatusMessage = $"窗口元素 API：{value.Label}";
    }

    /// <summary>截图取帧 API：auto（WGC 优先 / GDI 兜底）/ wgc / gdi。</summary>
    [ObservableProperty]
    private SettingsChoiceOption _selectedCaptureApi = null!;

    public IReadOnlyList<SettingsChoiceOption> CaptureApiOptions { get; } =
    [
        new("auto", "自动（平时 GDI，HDR 用 WGC）"),
        new("wgc", "Windows Graphics Capture"),
        new("gdi", "GDI")
    ];

    partial void OnSelectedCaptureApiChanged(SettingsChoiceOption value)
    {
        _settings = _settings with { CaptureApi = value.Key };
        _store.Save(_settings);
        ScreenCapture.Api = value.Key switch
        {
            "gdi" => CaptureApi.Gdi,
            "wgc" => CaptureApi.Wgc,
            _ => CaptureApi.Auto
        };

        StatusMessage = $"截图捕获 API：{value.Label}";
    }

    [ObservableProperty]
    private bool _captureShowCursor;

    partial void OnCaptureShowCursorChanged(bool value)
    {
        _settings = _settings with { CaptureShowCursor = value };
        _store.Save(_settings);
        ScreenCapture.ShowCursor = value;
    }

    [ObservableProperty]
    private bool _captureUiInScroll = true;

    partial void OnCaptureUiInScrollChanged(bool value)
    {
        _settings = _settings with { CaptureUiInScroll = value };
        _store.Save(_settings);
    }

    [ObservableProperty]
    private bool _doubleCtrlSearchEnabled = true;

    [ObservableProperty]
    private bool _trimMemoryWhenIdle = true;

    /// <summary>
    /// 允许插件通过宿主代理联网。默认关；打开后需要联网的工具才会变成可用
    /// （目前是 OCR 的公式模型下载）。
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownloadFormulaModel))]
    private bool _allowPluginNetwork;

    partial void OnDoubleCtrlSearchEnabledChanged(bool value)
    {
        _settings = _settings with { DoubleCtrlSearchEnabled = value };
        _store.Save(_settings);
        DoubleCtrlSearchEnabledChanged?.Invoke(value);
    }

    partial void OnTrimMemoryWhenIdleChanged(bool value)
    {
        _settings = _settings with { TrimMemoryWhenIdle = value };
        _store.Save(_settings);
    }

    partial void OnAllowPluginNetworkChanged(bool value)
    {
        _settings = _settings with { AllowPluginNetwork = value };
        _store.Save(_settings);

        // 下载按钮与状态文案都跟这个开关走；正在下载时不要被覆盖
        if (!FormulaModelBusy)
            RefreshFormulaModel();
    }

    /// <summary>设置页的索引盘选项。</summary>
    public ObservableCollection<IndexDriveOptionViewModel> IndexDriveOptions { get; } = [];

    /// <summary>用户勾选/取消索引盘后保存，并同步给索引服务。</summary>
    private void SaveIndexedDrives()
    {
        if (_initializingIndexDrives)
            return;

        var selectedDrives = IndexDriveOptions
            .Where(option => option.IsSelected)
            .Select(option => option.Drive)
            .ToArray();

        _settings = _settings with { IndexedDrives = selectedDrives };
        _store.Save(_settings);

        StatusMessage = ApplyDriveSelectionToService(selectedDrives);
    }

    /// <summary>
    /// 把盘符选择交给服务：服务返回的 SetMachineSettings 只接受管理员调用，
    /// 所以这里用管理员权限启动服务 exe 的 --set-drives 入口。
    /// </summary>
    private static string ApplyDriveSelectionToService(IReadOnlyList<string> selectedDrives)
    {
        var serviceExe = FindIndexServiceExe();

        if (serviceExe is null)
            return "未找到索引服务程序；索引盘设置已保存";

        try
        {
            var drives = string.Join(",", selectedDrives);

            using var process = Process.Start(new ProcessStartInfo(
                serviceExe,
                $"--set-drives \"{drives}\"")
            {
                Verb = "runas",
                UseShellExecute = true,
                CreateNoWindow = true
            });

            if (process is null)
                return "索引盘设置已保存，但无法启动索引服务";

            process.WaitForExit();

            return process.ExitCode == 0
                ? selectedDrives.Count == 0
                    ? "已停止索引所有磁盘"
                    : $"索引磁盘已更新：{string.Join("、", selectedDrives)}"
                : "索引盘设置已保存，但服务应用失败";
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            // 1223 = 用户在 UAC 里点了“否”
            return $"索引盘设置已保存；服务同步已取消：{ex.Message}";
        }
        catch (Exception ex)
        {
            return $"索引盘设置已保存，但同步到服务失败：{ex.Message}";
        }
    }

    /// <summary>删除现有索引并重建；首次会弹出管理员确认。</summary>
    public void RebuildIndex()
    {
        if (_fileIndex is null)
        {
            StatusMessage = "文件索引未初始化";
            return;
        }

        _fileIndex.Rebuild();
        StatusMessage = "正在重建文件索引（会弹出管理员确认）…";
    }

    private static string FormatDriveLabel(string drive)
    {
        try
        {
            var info = new DriveInfo(drive + ":\\");
            var label = string.IsNullOrWhiteSpace(info.VolumeLabel)
                ? info.DriveFormat
                : info.VolumeLabel;

            return $"{drive}:  {label}";
        }
        catch
        {
            return $"{drive}:";
        }
    }

    /// <summary>安装索引服务（需要管理员权限，会弹 UAC）。</summary>
    public void InstallIndexService() => RunIndexServiceCommand("--install", "安装");

    /// <summary>卸载索引服务（需要管理员权限，会弹 UAC）。</summary>
    public void UninstallIndexService() => RunIndexServiceCommand("--uninstall", "卸载");

    private void RunIndexServiceCommand(string argument, string action)
    {
        var exe = FindIndexServiceExe();

        if (exe is null)
        {
            StatusMessage = "未找到索引服务程序（index-service\\Sparrow.IndexService.exe）";
            return;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(exe, argument)
            {
                Verb = "runas",
                UseShellExecute = true,
                CreateNoWindow = true
            });

            process?.WaitForExit();

            if (process is { ExitCode: 0 })
            {
                StatusMessage = $"索引服务{action}成功";
                _fileIndex?.Rebuild();
            }
            else
            {
                StatusMessage = $"索引服务{action}返回 {process?.ExitCode}";
            }
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            // 1223 = 用户在 UAC 里点了“否”
            StatusMessage = $"索引服务{action}已取消或被拒绝：{ex.Message}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"索引服务{action}失败：{ex.Message}";
        }
    }

    private static string? FindIndexServiceExe()
    {
        var candidates = new[]
        {
            Path.Combine(
                AppContext.BaseDirectory,
                "index-service",
                "Sparrow.IndexService.exe"),
            Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory,
                "..", "..", "..", "..",
                "Sparrow.IndexService", "bin", "Release", "net10.0-windows",
                "Sparrow.IndexService.exe"))
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    [ObservableProperty]
    private bool _captureRestoreColors = true;

    partial void OnCaptureRestoreColorsChanged(bool value)
    {
        _settings = _settings with { CaptureRestoreColors = value };
        _store.Save(_settings);
        ScreenCapture.RestoreColors = value;
    }

    /// <summary>选区边框颜色；同时用于十字辅助线和悬停候选框。</summary>
    [ObservableProperty]
    private SettingsChoiceOption _selectionBorderColor = null!;

    public IReadOnlyList<SettingsChoiceOption> SelectionBorderColorOptions { get; } =
    [
        new("#E5A44C", "琥珀（默认）"),
        new("#4C9AFF", "蓝色"),
        new("#3DD68C", "绿色"),
        new("#FF6B6B", "红色"),
        new("#FFFFFF", "白色"),
        new("#22D3EE", "青色"),
        new("#C084FC", "紫色")
    ];

    partial void OnSelectionBorderColorChanged(SettingsChoiceOption value)
    {
        _settings = _settings with { SelectionBorderColor = value.Key };
        _store.Save(_settings);
        StatusMessage = $"选区边框颜色：{value.Label}";
    }

    /// <summary>数据目录：剪贴板/模型/录制/历史；空 = 默认的 %LOCALAPPDATA%\Sparrow。</summary>
    [ObservableProperty]
    private string _dataDirectory = string.Empty;

    public string DataDirectoryDisplay =>
        string.IsNullOrWhiteSpace(DataDirectory) ? SparrowPaths.ConfigRoot : DataDirectory;

    partial void OnDataDirectoryChanged(string value)
    {
        _settings = _settings with { DataDirectory = value };
        _store.Save(_settings);
        OnPropertyChanged(nameof(DataDirectoryDisplay));
        OnPropertyChanged(nameof(ModelDirectoryDisplay));
        OnPropertyChanged(nameof(RecordDirectoryDisplay));
        StatusMessage = "数据目录已更改，重启后生效";
    }

    /// <summary>离线模型目录；空 = 数据目录下的 models。</summary>
    [ObservableProperty]
    private string _modelDirectory = string.Empty;

    public string ModelDirectoryDisplay =>
        string.IsNullOrWhiteSpace(ModelDirectory)
            ? Path.Combine(DataDirectoryDisplay, "models")
            : ModelDirectory;

    partial void OnModelDirectoryChanged(string value)
    {
        _settings = _settings with { ModelDirectory = value };
        _store.Save(_settings);
        OnPropertyChanged(nameof(ModelDirectoryDisplay));
        StatusMessage = "模型目录已更改，重启后生效";
    }

    /// <summary>组件目录（公式模型、OCR 表格等）；空 = %LOCALAPPDATA%\Sparrow\components。</summary>
    [ObservableProperty]
    private string _componentsDirectory = string.Empty;

    public string ComponentsDirectoryDisplay =>
        string.IsNullOrWhiteSpace(ComponentsDirectory)
            ? Path.Combine(SparrowPaths.ConfigRoot, "components")
            : ComponentsDirectory;

    partial void OnComponentsDirectoryChanged(string value)
    {
        _settings = _settings with { ComponentsDirectory = value };
        _store.Save(_settings);
        OnPropertyChanged(nameof(ComponentsDirectoryDisplay));
        StatusMessage = "组件目录已更改，重启后生效；已有模型需要重新下载或手动移动";
    }

    /// <summary>录制文件目录；空 = 数据目录下的 recordings。</summary>
    [ObservableProperty]
    private string _recordDirectory = string.Empty;

    public string RecordDirectoryDisplay =>
        string.IsNullOrWhiteSpace(RecordDirectory)
            ? Path.Combine(DataDirectoryDisplay, "recordings")
            : RecordDirectory;

    partial void OnRecordDirectoryChanged(string value)
    {
        _settings = _settings with { RecordDirectory = value };
        _store.Save(_settings);
        OnPropertyChanged(nameof(RecordDirectoryDisplay));
        StatusMessage = "录制目录已更改，重启后生效";
    }

    /// <summary>日志目录固定：启动早期就要写日志，不能依赖设置。</summary>
    public string LogDirectoryDisplay => SparrowPaths.Logs;

    [ObservableProperty]
    private string _clipboardPanelHotkey = "Ctrl+Alt+B";

    [ObservableProperty]
    private bool _startWithWindows;

    /// <summary>历史最多保留条数；改完立即保存并清理。</summary>
    [ObservableProperty]
    private int _historyMaxEntries = 500;

    /// <summary>历史保留天数；0 表示不按天数清理。</summary>
    [ObservableProperty]
    private int _historyRetentionDays;

    /// <summary>是否记录剪贴板历史。改完立即生效：监听暂停 / 恢复，已记录的内容保留。</summary>
    [ObservableProperty]
    private bool _clipboardHistoryEnabled = true;

    /// <summary>是否接管 Win+V。改完立即安装 / 卸载低级键盘钩子。</summary>
    [ObservableProperty]
    private bool _clipboardWinVEnabled;

    /// <summary>当前 provider 预设；切换后自动填端点与默认模型。</summary>
    [ObservableProperty]
    private AiProviderPreset? _selectedAiProvider;

    [ObservableProperty]
    private bool _aiEnabled;

    [ObservableProperty]
    private string _aiBaseUrl = string.Empty;

    [ObservableProperty]
    private string _aiModel = string.Empty;

    /// <summary>只用于输入新密钥；已保存的密钥不会回显。</summary>
    [ObservableProperty]
    private string _aiKey = string.Empty;

    [ObservableProperty]
    private double _aiTemperature = 0.2;

    [ObservableProperty]
    private int _aiMaxTokens = 2048;

    [ObservableProperty]
    private string? _aiStatus;

    /// <summary>离线模型的自托管镜像根地址；空表示只用内置源。</summary>
    [ObservableProperty]
    private string _localModelMirror = string.Empty;

    /// <summary>更新清单（update.json）地址；空 = 使用内置的 GitHub Releases 源。</summary>
    [ObservableProperty]
    private string _updateFeedUrl = string.Empty;

    [ObservableProperty]
    private string? _updateStatus;

    [ObservableProperty]
    private bool _isCheckingUpdate;

    public bool IsNotCheckingUpdate => !IsCheckingUpdate;

    partial void OnIsCheckingUpdateChanged(bool value) =>
        OnPropertyChanged(nameof(IsNotCheckingUpdate));

    /// <summary>当前设置分段；默认插件页，和进入设置的习惯一致。</summary>
    [ObservableProperty]
    private SettingsSection _selectedSection = SettingsSection.Plugins;

    public bool IsPluginsSelected => SelectedSection == SettingsSection.Plugins;

    public bool IsModelSelected => SelectedSection == SettingsSection.Model;

    public bool IsHotkeysSelected => SelectedSection == SettingsSection.Hotkeys;

    public bool IsTraySelected => SelectedSection == SettingsSection.Tray;

    public bool IsGeneralSelected => SelectedSection == SettingsSection.General;

    public bool IsLanShareSelected => SelectedSection == SettingsSection.LanShare;

    public bool IsDataSelected => SelectedSection == SettingsSection.Data;

    public bool IsAboutSelected => SelectedSection == SettingsSection.About;

    // ---- 局域网互传 ----

    public bool LanShareEnabled
    {
        get => _settings.LanShare.Enabled;
        set
        {
            if (_settings.LanShare.Enabled == value)
                return;

            _settings.LanShare.Enabled = value;
            SaveLanShare(apply: true);
            OnPropertyChanged();
        }
    }

    public string LanShareAlias
    {
        get => _settings.LanShare.DeviceAlias;
        set
        {
            if (_settings.LanShare.DeviceAlias == value)
                return;

            _settings.LanShare.DeviceAlias = value;
            SaveLanShare(apply: false);
            OnPropertyChanged();
        }
    }

    public string LanSharePortText
    {
        get => _settings.LanShare.Port.ToString();
        set
        {
            if (!int.TryParse(value, out var port) || port is < 1 or > 65535)
                return;

            if (_settings.LanShare.Port == port)
                return;

            _settings.LanShare.Port = port;
            SaveLanShare(apply: false);
            OnPropertyChanged();
        }
    }

    public string LanShareReceiveDirectory
    {
        get => _settings.LanShare.DownloadDirectory;
        set
        {
            if (_settings.LanShare.DownloadDirectory == value)
                return;

            _settings.LanShare.DownloadDirectory = value;
            SaveLanShare(apply: false);
            OnPropertyChanged();
        }
    }

    public string LanSharePin
    {
        get => _settings.LanShare.ReceivePin ?? string.Empty;
        set
        {
            var pin = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (_settings.LanShare.ReceivePin == pin)
                return;

            _settings.LanShare.ReceivePin = pin;
            SaveLanShare(apply: true);
            OnPropertyChanged();
        }
    }

    public bool LanShareQuickSave
    {
        get => _settings.LanShare.QuickSave;
        set
        {
            if (_settings.LanShare.QuickSave == value)
                return;

            _settings.LanShare.QuickSave = value;
            SaveLanShare(apply: true);
            OnPropertyChanged();
        }
    }

    /// <summary>当前互传服务的运行状态，展示在设置页。</summary>
    public string LanShareStatusText
    {
        get
        {
            var manager = LocalSendServiceManager.Instance;

            if (!manager.IsRunning)
                return "未运行";

            var info = manager.DiscoveryService?.LocalInfo;
            return info is null
                ? "运行中"
                : $"运行中 · {info.Alias} · 端口 {info.Port}";
        }
    }

    private void SaveLanShare(bool apply)
    {
        _store.Save(_settings);

        if (apply)
        {
            LocalSendServiceManager.Instance.ApplySettings(_settings.LanShare);
            OnPropertyChanged(nameof(LanShareStatusText));
            StatusMessage = LocalSendServiceManager.Instance.IsRunning
                ? "局域网互传已启动"
                : "局域网互传未启动";
        }
    }

    /// <summary>设备名/端口/接收目录改完后点「应用并重启」。</summary>
    public void ApplyLanShareSettings()
    {
        SaveLanShare(apply: true);
        StatusMessage = LanShareStatusText;
    }

    /// <summary>全部插件注册的工具总数（关于页指标用）。</summary>
    public int ToolCount => Plugins.Sum(plugin => plugin.ToolCount);

    partial void OnSelectedSectionChanged(SettingsSection value)
    {
        OnPropertyChanged(nameof(IsPluginsSelected));
        OnPropertyChanged(nameof(IsModelSelected));
        OnPropertyChanged(nameof(IsHotkeysSelected));
        OnPropertyChanged(nameof(IsTraySelected));
        OnPropertyChanged(nameof(IsGeneralSelected));
        OnPropertyChanged(nameof(IsLanShareSelected));
        OnPropertyChanged(nameof(IsDataSelected));
        OnPropertyChanged(nameof(IsAboutSelected));

        // 工具热键列表才需要工具注册表：切到热键分段时才加载插件，冷启动路径保持零加载
        if (value == SettingsSection.Hotkeys && !_toolHotkeysLoaded)
            ReloadToolHotkeys();

        if (value == SettingsSection.Tray)
            ReloadTrayMenu();

        if (value == SettingsSection.LanShare)
            OnPropertyChanged(nameof(LanShareStatusText));
    }

    public void SelectSection(SettingsSection section) => SelectedSection = section;

    [ObservableProperty]
    private string? _statusMessage;

    public void Reload()
    {
        Plugins.Clear();

        foreach (var candidate in _catalog.ScanCandidates())
        {
            var manifest = candidate.Manifest;
            if (manifest is null)
                continue;

            var enabled = !_settings.DisabledPlugins.Contains(manifest.Id, StringComparer.Ordinal);

            Plugins.Add(new PluginItemViewModel(
                manifest.Id,
                manifest.Name,
                manifest.Version,
                manifest.Tools.Length,
                enabled)
            {
                Changed = Persist
            });
        }

        // 插件列表变了（重新扫描后），工具热键行需要跟着重建；没显示过热键分段就不碰注册表
        if (_toolHotkeysLoaded)
            ReloadToolHotkeys();

        OnPropertyChanged(nameof(ToolCount));
    }

    /// <summary>工具热键行：工具全集（注册表）按名称排序，预填已配置值。</summary>
    private void ReloadToolHotkeys()
    {
        ToolHotkeys.Clear();
        _toolHotkeysLoaded = true;

        try
        {
            var entries = _catalog.GetRegistry().Search(null, int.MaxValue);
            foreach (var entry in entries.OrderBy(entry => entry.Descriptor.Name, StringComparer.Ordinal))
            {
                var id = entry.Descriptor.Id;
                var configured = _settings.ToolHotkeys.TryGetValue(id, out var hotkey)
                    ? hotkey
                    : string.Empty;

                ToolHotkeys.Add(new ToolHotkeyRowViewModel(id, entry.Descriptor.Name, configured));
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载工具列表失败：{ex.Message}";
        }

        OnPropertyChanged(nameof(HasToolHotkeys));
    }

    /// <summary>解析并保存热键。重启生效——重建热键需要重启消息循环，M1 不做运行时热切换。</summary>
    public void SaveHotkeys()
    {
        if (!HotkeyText.TryParse(SearchHotkey, out var searchModifiers, out var searchKey)
            || !HotkeyText.TryParse(CaptureHotkey, out var captureModifiers, out var captureKey)
            || !HotkeyText.TryParse(RecordHotkey, out var recordModifiers, out var recordKey)
            || !HotkeyText.TryParse(ClipboardPanelHotkey, out var panelModifiers, out var panelKey))
        {
            StatusMessage = "热键格式错误，示例：Ctrl+Alt+S";
            return;
        }

        var searchText = HotkeyText.Format(searchModifiers, searchKey);
        var captureText = HotkeyText.Format(captureModifiers, captureKey);
        var recordText = HotkeyText.Format(recordModifiers, recordKey);
        var panelText = HotkeyText.Format(panelModifiers, panelKey);

        // 文件搜索热键允许留空（只保留双击 Ctrl）
        var fileSearchText = string.Empty;

        if (!string.IsNullOrWhiteSpace(FileSearchHotkey))
        {
            if (!HotkeyText.TryParse(FileSearchHotkey, out var fileSearchModifiers, out var fileSearchKey))
            {
                StatusMessage = "文件搜索热键格式不正确，示例：Ctrl+Alt+F";
                return;
            }

            fileSearchText = HotkeyText.Format(fileSearchModifiers, fileSearchKey);
        }

        // 演示白板两个热键允许留空（与其他软件冲突时可解绑，只留托盘入口）
        var presenterText = string.Empty;
        var presenterResumeText = string.Empty;

        if (!string.IsNullOrWhiteSpace(PresenterHotkey))
        {
            if (!HotkeyText.TryParse(PresenterHotkey, out var presenterModifiers, out var presenterKey))
            {
                StatusMessage = "演示白板热键格式不正确，示例：Ctrl+Alt+W";
                return;
            }

            presenterText = HotkeyText.Format(presenterModifiers, presenterKey);
        }

        if (!string.IsNullOrWhiteSpace(PresenterResumeHotkey))
        {
            if (!HotkeyText.TryParse(PresenterResumeHotkey, out var resumeModifiers, out var resumeKey))
            {
                StatusMessage = "演示切回绘制热键格式不正确，示例：Ctrl+Alt+D";
                return;
            }

            presenterResumeText = HotkeyText.Format(resumeModifiers, resumeKey);
        }

        // 同一组合被注册两次时 RegisterHotKey 会静默失败，这里先拦下来
        if (string.Equals(searchText, captureText, StringComparison.OrdinalIgnoreCase))
        {
            StatusMessage = $"热键重复：{captureText}";
            return;
        }

        if (string.Equals(panelText, searchText, StringComparison.OrdinalIgnoreCase)
            || string.Equals(panelText, captureText, StringComparison.OrdinalIgnoreCase))
        {
            StatusMessage = $"热键重复：{panelText}";
            return;
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            searchText,
            captureText,
            recordText,
            panelText
        };

        if (fileSearchText.Length > 0 && !used.Add(fileSearchText))
        {
            StatusMessage = $"热键重复：{fileSearchText}";
            return;
        }

        // 【修改点】演示白板热键参与全局去重，防止 RegisterHotKey 静默失败
        if (presenterText.Length > 0 && !used.Add(presenterText))
        {
            StatusMessage = $"热键重复：{presenterText}";
            return;
        }

        if (presenterResumeText.Length > 0 && !used.Add(presenterResumeText))
        {
            StatusMessage = $"热键重复：{presenterResumeText}";
            return;
        }

        var recognizeKey = string.Empty;
        var translateKey = string.Empty;
        var copyKey = string.Empty;
        var saveKey = string.Empty;
        var pinKey = string.Empty;
        var scrollKey = string.Empty;
        var colorKey = string.Empty;
        var ocrBoxKey = string.Empty;

        if (!TryNormalizeCaptureKey(CaptureRecognizeKey, out recognizeKey)
            || !TryNormalizeCaptureKey(CaptureTranslateKey, out translateKey)
            || !TryNormalizeCaptureKey(CaptureCopyKey, out copyKey)
            || !TryNormalizeCaptureKey(CaptureSaveKey, out saveKey)
            || !TryNormalizeCaptureKey(CapturePinKey, out pinKey)
            || !TryNormalizeCaptureKey(CaptureScrollKey, out scrollKey)
            || !TryNormalizeCaptureKey(CaptureColorKey, out colorKey)
            || !TryNormalizeCaptureKey(CaptureOcrBoxKey, out ocrBoxKey))
        {
            StatusMessage = "截图窗口快捷键格式错误，示例：R 或 Ctrl+C；留空表示禁用";
            return;
        }

        var toolHotkeys = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var row in ToolHotkeys)
        {
            var text = row.HotkeyText.Trim();
            if (text.Length == 0)
                continue;

            if (!HotkeyText.TryParse(text, out var modifiers, out var key))
            {
                StatusMessage = $"「{row.Name}」的热键格式错误，示例：Ctrl+Alt+P";
                return;
            }

            var formatted = HotkeyText.Format(modifiers, key);
            if (!used.Add(formatted))
            {
                StatusMessage = $"热键重复：{formatted}";
                return;
            }

            toolHotkeys[row.ToolId] = formatted;
        }

        _settings = _settings with
        {
            SearchHotkey = searchText,
            FileSearchHotkey = fileSearchText,
            CaptureHotkey = captureText,
            RecordHotkey = recordText,
            ClipboardPanelHotkey = panelText,
            PresenterHotkey = presenterText,
            PresenterResumeHotkey = presenterResumeText,
            CaptureRecognizeKey = recognizeKey,
            CaptureTranslateKey = translateKey,
            CaptureCopyKey = copyKey,
            CaptureSaveKey = saveKey,
            CapturePinKey = pinKey,
            CaptureScrollKey = scrollKey,
            CaptureColorKey = colorKey,
            CaptureOcrBoxKey = ocrBoxKey,
            ToolHotkeys = toolHotkeys
        };

        _store.Save(_settings);
        StatusMessage = "已保存，截图窗口快捷键立即生效，全局热键重启后生效";
    }

    /// <summary>校验并规范化截图窗口内的动作键；空字符串 = 禁用。</summary>
    private static bool TryNormalizeCaptureKey(string? text, out string normalized)
    {
        normalized = string.Empty;

        if (string.IsNullOrWhiteSpace(text))
            return true;

        if (!HotkeyText.TryParse(text, out var modifiers, out var virtualKey))
            return false;

        normalized = HotkeyText.Format(modifiers, virtualKey);
        return true;
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        var ok = value ? _startup.Enable() : _startup.Disable();
        StatusMessage = ok
            ? (value ? "已启用开机自启" : "已关闭开机自启")
            : "修改开机自启失败，详情见日志";
    }

    partial void OnHistoryMaxEntriesChanged(int value) => PersistHistory();

    partial void OnHistoryRetentionDaysChanged(int value) => PersistHistory();

    /// <summary>剪贴板历史开关：立即生效并落盘，已记录的内容不删除。</summary>
    partial void OnClipboardHistoryEnabledChanged(bool value)
    {
        if (value == _settings.ClipboardHistoryEnabled)
            return;

        _settings = _settings with { ClipboardHistoryEnabled = value };
        _store.Save(_settings);
        ClipboardHistoryEnabledChanged?.Invoke(value);
        StatusMessage = value ? "已恢复记录剪贴板历史" : "已暂停记录剪贴板历史（已记录的内容保留）";
    }

    /// <summary>托盘切换热键策略后，同步 VM 持有的设置快照，避免后续保存把托盘改动覆盖掉。</summary>
    internal void SyncHotkeyPolicy(bool disabled, bool disableInGame)
    {
        _settings = _settings with
        {
            HotkeysDisabled = disabled,
            DisableHotkeysInGame = disableInGame
        };

        OnPropertyChanged(nameof(HotkeysDisabled));
        OnPropertyChanged(nameof(HotkeysActive));
    }

    /// <summary>全局快捷键是否被手动暂停（托盘里的「禁用快捷键」）。</summary>
    public bool HotkeysDisabled => _settings.HotkeysDisabled;

    /// <summary>快捷键是否处于可用状态；设置页用它显示提示。</summary>
    public bool HotkeysActive => !_settings.HotkeysDisabled;

    /// <summary>设置页点「恢复快捷键」时通知宿主解除暂停。</summary>
    public event Action? ResumeHotkeysRequested;

    public void RequestResumeHotkeys() => ResumeHotkeysRequested?.Invoke();

    /// <summary>Win+V 接管开关：立即生效并落盘。</summary>
    partial void OnClipboardWinVEnabledChanged(bool value)
    {
        if (value == _settings.ClipboardWinVEnabled)
            return;

        _settings = _settings with { ClipboardWinVEnabled = value };
        _store.Save(_settings);
        ClipboardWinVEnabledChanged?.Invoke(value);
        StatusMessage = value
            ? "已接管 Win+V；关闭开关后恢复系统剪贴板"
            : "已释放 Win+V；系统剪贴板快捷键恢复";
    }

    /// <summary>剪贴板保留策略改完立即清理一次；容量以 MB 存配置。</summary>
    partial void OnClipboardRetentionDaysChanged(int value) => PersistClipboardRetention();

    partial void OnClipboardMaxMbChanged(long value) => PersistClipboardRetention();

    private void PersistClipboardRetention()
    {
        var maxBytes = Math.Max(0, ClipboardMaxMb) * 1024 * 1024;

        if (ClipboardRetentionDays == _settings.ClipboardHistoryRetentionDays
            && maxBytes == _settings.ClipboardHistoryMaxBytes)
        {
            return;
        }

        _settings = _settings with
        {
            ClipboardHistoryRetentionDays = ClipboardRetentionDays,
            ClipboardHistoryMaxBytes = maxBytes
        };

        _store.Save(_settings);
        ClipboardRetentionChanged?.Invoke(ClipboardRetentionDays, maxBytes);
        StatusMessage = "剪贴板保留策略已更新，立即生效";
    }

    /// <summary>
    /// 保存历史保留策略。XAML 初始化绑定时可能先写一次默认值，
    /// 和已保存值相同就直接跳过，避免启动时无谓地重写 settings.json。
    /// </summary>
    private void PersistHistory()
    {
        if (HistoryMaxEntries == _settings.HistoryMaxEntries
            && HistoryRetentionDays == _settings.HistoryRetentionDays)
            return;

        _settings = _settings with
        {
            HistoryMaxEntries = HistoryMaxEntries,
            HistoryRetentionDays = HistoryRetentionDays
        };

        _store.Save(_settings);
        HistoryRetentionChanged?.Invoke(HistoryMaxEntries, HistoryRetentionDays);
        StatusMessage = "历史保留策略已保存";
    }

    partial void OnSelectedAiProviderChanged(AiProviderPreset? value)
    {
        if (value is null)
            return;

        // 「自定义」保留用户已填的端点，不覆盖
        if (value.Key == "custom")
            return;

        // 只在当前端点/模型仍是某个预设默认值时套用新预设，
        // 避免用户在设置页加载时把自定义端点覆盖掉
        var currentIsPresetDefault = AiProviders.All.Any(provider =>
            provider.Key != "custom"
            && string.Equals(provider.BaseUrl, AiBaseUrl, StringComparison.OrdinalIgnoreCase)
            && string.Equals(provider.Model, AiModel, StringComparison.Ordinal));

        if (!string.IsNullOrWhiteSpace(AiBaseUrl) && !currentIsPresetDefault)
            return;

        // 用户主动切换 provider 时，带出该家的默认端点与模型
        AiBaseUrl = value.BaseUrl;
        AiModel = value.Model;
    }

    /// <summary>保存模型配置；密钥单独加密保存，留空表示不修改。</summary>
    public void SaveAiSettings()
    {
        _settings = _settings with
        {
            AiEnabled = AiEnabled,
            AiProvider = SelectedAiProvider?.Key ?? "custom",
            AiBaseUrl = AiBaseUrl.Trim(),
            AiModel = AiModel.Trim(),
            AiTemperature = AiTemperature,
            AiMaxTokens = AiMaxTokens
        };

        _store.Save(_settings);

        if (!string.IsNullOrWhiteSpace(AiKey))
        {
            _secrets?.Save(AiKey);
            AiKey = string.Empty;
        }

        _ai?.Configure(_settings);
        AiStatus = _ai?.IsAvailable == true
            ? "模型配置已保存"
            : "已保存，但还缺少 API Key 或有效端点";
    }

    /// <summary>用当前配置发一条最小请求，验证端点、密钥和模型名。</summary>
    public async Task TestAiAsync()
    {
        if (_ai is null)
        {
            AiStatus = "模型模块未初始化";
            return;
        }

        SaveAiSettings();

        if (!_ai.IsAvailable)
        {
            AiStatus = "还缺少 API Key 或有效端点";
            return;
        }

        AiStatus = "正在测试…";

        try
        {
            var response = await _ai.CompleteAsync(
                new AiRequest
                {
                    Messages = [new AiMessage(AiRole.User, "只回复单词：pong")],
                    Temperature = 0,
                    MaxTokens = 16
                },
                CancellationToken.None);

            AiStatus = $"连接成功：{response.Text}";
        }
        catch (AiException ex)
        {
            AiStatus = ex.Message;
        }
        catch (Exception ex)
        {
            AiStatus = $"测试失败：{ex.Message}";
        }
    }

    public void ClearAiKey()
    {
        _secrets?.Save(null);
        _ai?.Configure(_settings);
        AiStatus = "API Key 已清除";
    }

    /// <summary>
    /// 检查更新：读 update.json → 比较版本 → 下载完整安装包并校验 SHA-256。
    ///
    /// 只有 Inno 安装版才允许原地升级；开发态和绿色版直接提示，
    /// 避免把第二个副本装到别处。地址留空时使用内置的 GitHub Releases 源。
    /// </summary>
    public async Task CheckForUpdatesAsync()
    {
        if (IsCheckingUpdate)
            return;

        var url = UpdateService.ResolveFeedUrl(UpdateFeedUrl);

        // 先校验地址：地址本身有问题时，提示比「不是安装版」更有用，
        // 也让这两条分支在开发态下可测。
        if (!UpdateService.IsAllowedSource(url, out _))
        {
            UpdateStatus = "更新源必须是 HTTPS 地址";
            return;
        }

        if (!UpdateService.IsInstalledCopy())
        {
            UpdateStatus = "当前不是安装版，无法检查更新";
            return;
        }

        // 记住地址，下次进来直接可用
        var normalized = UpdateFeedUrl.Trim();
        if (!string.Equals(normalized, _settings.UpdateFeedUrl, StringComparison.Ordinal))
        {
            _settings = _settings with { UpdateFeedUrl = normalized };
            _store.Save(_settings);
        }

        IsCheckingUpdate = true;
        UpdateStatus = "正在检查…";

        try
        {
            var current = UpdateService.CurrentVersion;
            var manifest = await UpdateService
                .FetchManifestAsync(url, CancellationToken.None);

            if (!UpdateService.IsNewer(manifest.Version, current))
            {
                UpdateStatus = $"已是最新版本（{current.ToString(3)}）";
                return;
            }

            UpdateStatus = $"发现 {manifest.Version}，正在下载…";

            var progress = new Progress<double>(ratio =>
                UpdateStatus = $"正在下载 {ratio:P0}…");

            var installer = await UpdateService
                .DownloadAsync(manifest, progress, CancellationToken.None);

            UpdateStatus = "下载完成，正在重启安装…";
            UpdateService.LaunchInstaller(installer);
            UpdateReadyToInstall?.Invoke();
        }
        catch (Exception ex)
        {
            UpdateStatus = $"检查更新失败：{ex.Message}";
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    /// <summary>
    /// 保存自托管镜像地址（空 = 只用内置源）。
    /// 下载器运行期可改，不需要重建；下一次点「下载」就按新地址走。
    /// </summary>
    public void SaveLocalModelMirror()
    {
        var mirror = LocalModelMirror.Trim();

        if (string.Equals(mirror, _settings.LocalModelMirror, StringComparison.Ordinal))
        {
            StatusMessage = "镜像地址未变化";
            return;
        }

        _settings = _settings with { LocalModelMirror = mirror };
        _store.Save(_settings);

        if (_localModels is LocalModelManager manager)
            manager.MirrorUrl = mirror;

        StatusMessage = mirror.Length == 0 ? "已恢复内置下载源" : "镜像地址已保存";
    }

    /// <summary>
    /// 重新扫描插件目录。放在后台线程，避免加载 OCR 时卡住设置页。
    /// </summary>
    public async Task RescanAsync()
    {
        StatusMessage = "正在重新扫描…";

        try
        {
            await Task.Run(() =>
            {
                _catalog.Reload();
                _catalog.GetRegistry();
            });

            Reload();
            StatusMessage = $"已重新扫描：{Plugins.Count} 个插件";
        }
        catch (Exception ex)
        {
            StatusMessage = $"重新扫描失败：{ex.Message}";
        }
    }

    private void Persist()
    {
        var disabled = Plugins
            .Where(plugin => !plugin.IsEnabled)
            .Select(plugin => plugin.Id)
            .ToArray();

        _settings = _settings with { DisabledPlugins = disabled };
        _store.Save(_settings);
        StatusMessage = "插件设置已保存，重启应用生效";
    }
}

/// <summary>窗口元素 API 选项：Key 存进设置，Label 给界面看。</summary>
public sealed record SettingsChoiceOption(string Key, string Label);
