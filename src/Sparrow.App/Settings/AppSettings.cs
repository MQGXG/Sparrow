using Sparrow.App.Services.Capture;

namespace Sparrow.App.Settings;

using Sparrow.App.Services.LanShare;

/// <summary>
/// 用户设置。
///
/// 所有字段加在同一个文件里，靠 <see cref="SchemaVersion"/> 迁移。
/// 设置文件损坏时回退默认值，绝不让宿主起不来。
/// </summary>
public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>外观三态：system（跟随系统）/ light / dark；默认深色，保持既有识别度。</summary>
    public string Appearance { get; init; } = "dark";

    /// <summary>局域网互传（LocalSend 协议）设置；默认开启接收，App 常驻托盘时可用。</summary>
    public LocalSendSettingsModel LanShare { get; init; } = new();

    /// <summary>被禁用的插件 ID（等于插件目录名）。命中的插件不扫描、不加载、不进搜索结果。</summary>
    public string[] DisabledPlugins { get; init; } = [];

    /// <summary>
    /// 插件私有设置：pluginId → (key → value)。
    /// 由 <c>IToolHost.Settings</c> 写入，持久化在 settings.json 的 plugins 节点。
    /// </summary>
    public Dictionary<string, Dictionary<string, string>> Plugins { get; init; } = new(StringComparer.Ordinal);

    /// <summary>搜索面板热键，格式 "Ctrl+Alt+S"。</summary>
    public string SearchHotkey { get; init; } = "Ctrl+Alt+S";

    /// <summary>本机文件搜索热键；空字符串表示只使用双击 Ctrl。默认 Ctrl+Alt+F。</summary>
    public string FileSearchHotkey { get; init; } = "Ctrl+Alt+F";

    /// <summary>截图识别热键，格式 "Ctrl+Alt+C"。</summary>
    public string CaptureHotkey { get; init; } = "Ctrl+Alt+C";

    /// <summary>截图窗口内的动作键：单键或组合，空字符串表示禁用该快捷键。</summary>
    public string CaptureRecognizeKey { get; init; } = "R";
    public string CaptureTranslateKey { get; init; } = "T";
    public string CaptureCopyKey { get; init; } = "C";
    public string CaptureSaveKey { get; init; } = "S";
    public string CapturePinKey { get; init; } = "P";
    public string CaptureScrollKey { get; init; } = "G";
    public string CaptureColorKey { get; init; } = "I";
    public string CaptureOcrBoxKey { get; init; } = "B";

    /// <summary>剪贴板快取面板热键，格式 "Ctrl+Alt+B"；只呼出标题行 + 列表，不带主窗框架。</summary>
    public string ClipboardPanelHotkey { get; init; } = "Ctrl+Alt+B";

    /// <summary>是否接管 Win+V 打开 Sparrow 剪贴板；关闭时 Win+V 仍由系统处理。</summary>
    public bool ClipboardWinVEnabled { get; init; }

    /// <summary>手动禁用所有全局快捷键；托盘菜单可切换。</summary>
    public bool HotkeysDisabled { get; init; }

    /// <summary>检测到独占全屏 D3D 游戏时自动禁用全局快捷键；托盘菜单可切换。</summary>
    public bool DisableHotkeysInGame { get; init; }

    /// <summary>屏幕录制开始/停止热键，格式 "Ctrl+Alt+Shift+R"。</summary>
    public string RecordHotkey { get; init; } = "Ctrl+Alt+Shift+R";

    /// <summary>演示白板开/关热键，格式 "Ctrl+Alt+W"；空字符串表示不绑定。</summary>
    public string PresenterHotkey { get; init; } = "Ctrl+Alt+W";

    /// <summary>演示白板穿透模式下切回绘制的热键，格式 "Ctrl+Alt+D"；空字符串表示不绑定。</summary>
    public string PresenterResumeHotkey { get; init; } = "Ctrl+Alt+D";

    /// <summary>录屏编码器：auto / h264_qsv / h264_nvenc / h264_amf / h264_mf / libx264。</summary>
    public string RecordEncoder { get; init; } = "auto";

    /// <summary>录屏时是否默认开启摄像头画中画。</summary>
    public bool RecordCamera { get; init; }

    /// <summary>剪贴板快取面板是否置顶（标题行的图钉）。</summary>
    public bool ClipboardPanelTopmost { get; init; }

    /// <summary>
    /// 工具热键：工具 ID → 热键，例如 <c>"sparrow.window.pin": "Ctrl+Alt+P"</c>。
    /// 按下直接执行该工具（不打开面板）；工具被禁用时热键不会注册。
    /// </summary>
    public Dictionary<string, string> ToolHotkeys { get; init; } = [];

    /// <summary>
    /// 托盘菜单自定义顺序与内容；空数组 = 使用内置默认菜单。
    /// 条目可以是分隔线、内置动作或工具 ID，见 <see cref="TrayMenuItemConfig"/>。
    /// </summary>
    public List<TrayMenuItemConfig> TrayMenu { get; init; } = [];

    /// <summary>
    /// 托盘菜单是否已经落成显式配置。
    /// 旧版本会「自动把配了热键的工具加进菜单」，升级时一次性转成显式条目；
    /// 之后热键变化不再偷偷改菜单。
    /// </summary>
    public bool TrayMenuCustomized { get; init; }

    /// <summary>历史最多保留多少条；默认 500，和 M1 行为一致。</summary>
    public int HistoryMaxEntries { get; init; } = 500;

    /// <summary>历史保留天数；0 表示不按天数清理。</summary>
    public int HistoryRetentionDays { get; init; }

    /// <summary>是否记录剪贴板历史；默认开启，可随时关闭（隐私）。</summary>
    public bool ClipboardHistoryEnabled { get; init; } = true;

    /// <summary>剪贴板历史最多保留多少条；图片另存为 PNG 文件。</summary>
    /// <summary>剪贴板历史最多保留条数；容量上限内尽量多留。</summary>
    public int ClipboardHistoryMaxEntries { get; init; } = 1000;

    /// <summary>
    /// 默认数据目录（剪贴板历史、历史记录）；模型和录制可各自覆盖。
    /// 空 = %LOCALAPPDATA%\Sparrow。配置和日志仍固定在默认位置。
    /// </summary>
    public string DataDirectory { get; init; } = string.Empty;

    /// <summary>离线模型目录；空 = 数据目录下的 models。</summary>
    public string ModelDirectory { get; init; } = string.Empty;

    /// <summary>
    /// 按需下载的组件目录（公式模型、OCR 表格模型等）；空 = %LOCALAPPDATA%\Sparrow\components。
    /// 固定默认值的原因：插件进程和 worker 按这个路径找模型，不能跟着数据目录跑。
    /// </summary>
    public string ComponentsDirectory { get; init; } = string.Empty;

    /// <summary>录制文件目录；空 = 数据目录下的 recordings。</summary>
    public string RecordDirectory { get; init; } = string.Empty;

    /// <summary>剪贴板历史保留天数；0 表示不按天数清理。</summary>
    public int ClipboardHistoryRetentionDays { get; init; }

    /// <summary>剪贴板历史总容量上限（字节）；0 表示不限制。收藏条目不参与清理。</summary>
    public long ClipboardHistoryMaxBytes { get; init; } = 512L * 1024 * 1024;

    /// <summary>不记录这些来源进程名（如 chrome、1Password）；只影响之后的复制。</summary>
    public List<string> ClipboardExcludedApps { get; init; } = [];

    /// <summary>截图 OCR 识别框显示方式：all / hover / off。</summary>
    public string CaptureOcrBoxMode { get; init; } = "hover";

    /// <summary>窗口元素识别 API：auto / uia / msaa。</summary>
    public string CaptureElementApi { get; init; } = "auto";

    /// <summary>截图取帧 API：auto / wgc / gdi。</summary>
    public string CaptureApi { get; init; } = "auto";

    /// <summary>普通截图是否显示鼠标光标。</summary>
    public bool CaptureShowCursor { get; init; }

    /// <summary>滚动截图拼接结果里是否包含截图窗口及其工具栏。</summary>
    public bool CaptureUiInScroll { get; init; } = true;

    /// <summary>双击 Ctrl 是否唤出本机文件搜索。</summary>
    public bool DoubleCtrlSearchEnabled { get; init; } = true;

    /// <summary>用户选择要索引的固定盘（如 ["C","D"]）；空表示自动选择所有固定盘。</summary>
    public string[] IndexedDrives { get; init; } = [];

    /// <summary>是否还原放大镜全屏颜色滤镜。</summary>
    public bool CaptureRestoreColors { get; init; } = true;

    /// <summary>顺序粘贴热键：在目标应用里按下，写入队列下一条并模拟 Ctrl+V。</summary>
    public string QueuePasteHotkey { get; init; } = "Ctrl+Alt+V";

    /// <summary>AI 是否启用；默认关闭，用户显式配置后才可用。</summary>
    public bool AiEnabled { get; init; }

    /// <summary>provider 预设键：openai / deepseek / ollama / custom…</summary>
    public string AiProvider { get; init; } = "ollama";

    /// <summary>OpenAI 兼容端点，如 http://localhost:11434/v1。</summary>
    public string AiBaseUrl { get; init; } = "http://localhost:11434/v1";

    /// <summary>模型名。</summary>
    public string AiModel { get; init; } = "qwen2.5vl:7b";

    public double AiTemperature { get; init; } = 0.2;

    public int AiMaxTokens { get; init; } = 2048;

    /// <summary>
    /// 离线模型的自托管镜像根地址（可选）。
    /// 填了就先从 <c>{镜像}/{原文件名}</c> 下载，失败再回落到内置源。
    /// </summary>
    public string LocalModelMirror { get; init; } = string.Empty;

    /// <summary>截图标注颜色（#RRGGBB）。</summary>
    public string AnnotationColor { get; init; } = "#E5A44C";

    /// <summary>截取选区边框颜色（#RRGGBB）；同时用于十字辅助线和候选框。</summary>
    public string SelectionBorderColor { get; init; } = "#E5A44C";

    /// <summary>截图标注线宽（DIP）。</summary>
    public double AnnotationWidth { get; init; } = 3;

    /// <summary>马赛克默认用模糊（false = 像素化）。</summary>
    public bool AnnotationMosaicBlur { get; init; }

    /// <summary>选区尺寸角标单位：px（物理像素）或 dip。</summary>
    public string CaptureSizeUnit { get; init; } = "px";

    /// <summary>导出圆角半径（DIP）；0 = 不切。</summary>
    public double CaptureCornerRadius { get; init; }

    /// <summary>保存的标注样式（最多三个槽）。</summary>
    public List<AnnotationPreset> AnnotationPresets { get; init; } = [];

    /// <summary>截图工具条布局：每个 position 用 "|" 连接工具 id；空 = 默认。</summary>
    public List<string> CaptureToolPositions { get; init; } = [];

    /// <summary>被隐藏的截图工具 id（枚举名）。</summary>
    public List<string> CaptureToolHidden { get; init; } = [];

    /// <summary>截图工具条手动位置（相对显示器的 0–1 比例 [x, y]）；空 = 跟随选区。</summary>
    public List<double> CaptureToolbarPlacement { get; init; } = [];

    /// <summary>
    /// 更新清单地址（<c>update.json</c>）。默认指向官方 GitHub Releases；
    /// 可以改成自己的 HTTPS 目录，只接受 HTTPS（localhost 调试例外）。
    /// </summary>
    public string UpdateFeedUrl { get; init; } =
        "https://github.com/MQGXG/Sparrow/releases/latest/download/update.json";

    /// <summary>
    /// 没有窗口可见、安静一段时间之后，压缩托管堆并把工作集还给系统。
    ///
    /// 代价是之后第一次打开工作台会更慢（页要重新读回来），所以留了开关；
    /// 判断条件见 <c>IdleTrimPolicy</c>：系统内存紧张、刚裁过都不裁。
    /// </summary>
    public bool TrimMemoryWhenIdle { get; init; } = true;

    /// <summary>
    /// 允许插件通过宿主代理访问网络（默认关闭）。
    ///
    /// 关着的时候 <c>IToolHost.Http.IsAvailable</c> 为 false，需要联网的工具
    /// （比如 OCR 的公式模型下载）会被标记为不可用并给出原因，而不是静默失败。
    /// 打开后只放行 HTTPS，连接池与超时仍由宿主统一管理。
    /// </summary>
    public bool AllowPluginNetwork { get; init; }
}
