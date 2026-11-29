using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Sparrow.App.Services.Updates;

/// <summary>
/// 自建更新器：读 <c>update.json</c> → 下载完整安装包 → 校验 SHA-256 → 交给 PowerShell 助手安装。
///
/// 为什么不用新的可执行文件做助手：
/// 安装器要替换 <c>Sparrow.App.exe</c>，而「正在运行的那个 exe」无法被覆盖。
/// 用系统自带的 PowerShell 等待宿主退出、再静默运行 Inno 安装包，可以避免
/// 单独发布一个更新器项目，也不会出现「安装器把自己锁住」的问题。
/// </summary>
internal static class UpdateService
{
    /// <summary>设置里留空时使用的内置更新源（GitHub Releases 的最新 release 资产）。</summary>
    public const string DefaultFeedUrl =
        "https://github.com/MQGXG/Sparrow/releases/latest/download/update.json";

    /// <summary>Inno 安装器写入的注册表位置（当前用户）。</summary>
    private const string InstallRegistryKey = @"Software\MQGXG\Sparrow";

    private static readonly HttpClient Http = new()
    {
        // 安装包可能很大，给足下载时间；清单请求另外用短超时
        Timeout = TimeSpan.FromMinutes(10)
    };

    /// <summary>下载和更新助手脚本的固定目录（不跟随数据目录，避免更新时用户改过路径）。</summary>
    public static string UpdatesDirectory => Path.Combine(SparrowPaths.ConfigRoot, "updates");

    /// <summary>当前宿主版本（只比较 major.minor.build）。</summary>
    public static Version CurrentVersion
    {
        get
        {
            var version = typeof(UpdateService).Assembly.GetName().Version
                ?? new Version(0, 1, 0);
            return Normalize(version);
        }
    }

    /// <summary>设置里没填时回落到内置源。</summary>
    public static string ResolveFeedUrl(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? DefaultFeedUrl : configured.Trim();

    /// <summary>只接受 HTTPS；localhost 的 HTTP 留给本地调试。</summary>
    public static bool IsAllowedSource(string url, out Uri? uri)
    {
        uri = null;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed))
            return false;

        if (parsed.Scheme == Uri.UriSchemeHttps
            || (parsed.Scheme == Uri.UriSchemeHttp && parsed.IsLoopback))
        {
            uri = parsed;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 只有通过 Inno 安装的副本才允许原地升级。
    /// 开发态（dotnet run / bin 目录）和绿色版直接拒绝，避免把第二个副本装到别处。
    /// </summary>
    public static bool IsInstalledCopy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(InstallRegistryKey);
            if (key?.GetValue("InstallPath") is string installed && installed.Length > 0)
                return SameDirectory(installed, AppContext.BaseDirectory);
        }
        catch (Exception)
        {
            // 注册表不可读时退回默认安装目录判断
        }

        var fallback = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "Sparrow");

        return SameDirectory(fallback, AppContext.BaseDirectory);
    }

    /// <summary>下载并解析清单；任何字段不合法都抛 <see cref="InvalidDataException"/>。</summary>
    public static async Task<UpdateManifest> FetchManifestAsync(string feedUrl, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        using var response = await Http
            .GetAsync(feedUrl, HttpCompletionOption.ResponseContentRead, timeout.Token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content
            .ReadAsStringAsync(timeout.Token)
            .ConfigureAwait(false);

        var manifest = UpdateManifest.TryParse(json)
            ?? throw new InvalidDataException("更新清单格式无效");

        if (!Version.TryParse(manifest.Version.Trim(), out _))
            throw new InvalidDataException($"更新清单里的版本号无效：{manifest.Version}");

        if (!IsAllowedSource(manifest.InstallerUrl, out _))
            throw new InvalidDataException("安装包地址必须是 HTTPS");

        if (!IsSha256(manifest.Sha256))
            throw new InvalidDataException("更新清单缺少有效的 SHA-256");

        return manifest;
    }

    /// <summary>清单版本是否比当前版本新；只比较 major.minor.build。</summary>
    public static bool IsNewer(string candidate, Version current)
    {
        if (!Version.TryParse(candidate.Trim(), out var remote))
            return false;

        return Normalize(remote) > Normalize(current);
    }

    /// <summary>下载安装包、校验大小和哈希，成功后返回本地路径。</summary>
    public static async Task<string> DownloadAsync(
        UpdateManifest manifest,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        if (!Uri.TryCreate(manifest.InstallerUrl, UriKind.Absolute, out var installerUri)
            || !IsAllowedSource(manifest.InstallerUrl, out _))
            throw new InvalidDataException("安装包地址必须是 HTTPS");

        Directory.CreateDirectory(UpdatesDirectory);

        // 用解析后的版本号拼文件名，避免清单里的字符串带路径分隔符
        var version = Version.Parse(manifest.Version.Trim());
        var fileName = $"Sparrow-Setup-{Normalize(version).ToString(3)}.exe";
        var target = Path.Combine(UpdatesDirectory, fileName);
        var temp = target + ".part";

        try
        {
            using var response = await Http
                .GetAsync(installerUri, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength ?? manifest.Size;
            var nextReport = 0.02;

            await using (var input = await response.Content
                .ReadAsStreamAsync(ct)
                .ConfigureAwait(false))
            await using (var output = new FileStream(
                temp,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true))
            {
                var buffer = new byte[81920];
                long written = 0;
                int read;

                while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await output
                        .WriteAsync(buffer.AsMemory(0, read), ct)
                        .ConfigureAwait(false);

                    written += read;

                    if (total <= 0)
                        continue;

                    var ratio = (double)written / total;
                    if (ratio < nextReport)
                        continue;

                    progress?.Report(Math.Min(ratio, 1));
                    nextReport = ratio + 0.02;
                }
            }

            if (manifest.Size > 0 && new FileInfo(temp).Length != manifest.Size)
                throw new InvalidDataException("安装包大小与清单不一致");

            var actual = await ComputeSha256Async(temp, ct).ConfigureAwait(false);
            if (!actual.Equals(manifest.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("安装包 SHA-256 校验失败");

            File.Move(temp, target, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        DeleteOtherInstallers(target);
        return target;
    }

    /// <summary>
    /// 启动更新助手并立即返回。调用方随后应关闭宿主进程；
    /// 助手会等宿主退出，再静默运行安装器并重新启动。
    /// </summary>
    public static void LaunchInstaller(string installerPath)
    {
        if (!File.Exists(installerPath))
            throw new FileNotFoundException("找不到已下载的安装包", installerPath);

        var appExe = Path.Combine(AppContext.BaseDirectory, "Sparrow.App.exe");
        if (!File.Exists(appExe))
            throw new FileNotFoundException("找不到 Sparrow.App.exe", appExe);

        Directory.CreateDirectory(UpdatesDirectory);
        var scriptPath = Path.Combine(UpdatesDirectory, "apply-update.ps1");
        File.WriteAllText(scriptPath, ApplyScript, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh"
            ? "chinesesimplified"
            : "english";

        var startInfo = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = UpdatesDirectory
        };

        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-WindowStyle");
        startInfo.ArgumentList.Add("Hidden");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(scriptPath);
        startInfo.ArgumentList.Add("-ParentPid");
        startInfo.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add("-Installer");
        startInfo.ArgumentList.Add(installerPath);
        startInfo.ArgumentList.Add("-AppExe");
        startInfo.ArgumentList.Add(appExe);
        startInfo.ArgumentList.Add("-Language");
        startInfo.ArgumentList.Add(language);

        if (Process.Start(startInfo) is null)
            throw new InvalidOperationException("无法启动更新助手");
    }

    /// <summary>计算文件 SHA-256，返回小写十六进制。</summary>
    public static async Task<string> ComputeSha256Async(string path, CancellationToken ct = default)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);

        var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static Version Normalize(Version version) =>
        new(version.Major, version.Minor, Math.Max(version.Build, 0));

    private static bool IsSha256(string value)
    {
        if (value.Length != 64)
            return false;

        foreach (var c in value)
        {
            if (!char.IsAsciiHexDigit(c))
                return false;
        }

        return true;
    }

    private static bool SameDirectory(string left, string right)
    {
        static string NormalizePath(string path) =>
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

        return NormalizePath(left).Equals(NormalizePath(right), StringComparison.OrdinalIgnoreCase);
    }

    private static void DeleteOtherInstallers(string keep)
    {
        foreach (var file in Directory.EnumerateFiles(UpdatesDirectory, "Sparrow-Setup-*.exe"))
        {
            if (!string.Equals(file, keep, StringComparison.OrdinalIgnoreCase))
                TryDelete(file);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // 旧安装包被占用时留到下次，不影响当前更新
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// PowerShell 5.1 自带，目标机不需要额外运行时。
    /// 只使用 ASCII 字符，避免脚本编码问题。
    /// </summary>
    private const string ApplyScript = """
        param(
            [Parameter(Mandatory = $true)][int]$ParentPid,
            [Parameter(Mandatory = $true)][string]$Installer,
            [Parameter(Mandatory = $true)][string]$AppExe,
            [string]$Language = '',
            [int]$TimeoutSeconds = 30
        )

        $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
        while ((Get-Date) -lt $deadline) {
            if (-not (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue)) { break }
            Start-Sleep -Milliseconds 250
        }

        $arguments = @('/SILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CLOSEAPPLICATIONS')
        if ($Language) { $arguments += "/LANG=$Language" }

        $setup = Start-Process -FilePath $Installer -ArgumentList $arguments -Wait -PassThru -ErrorAction Stop

        if ($setup.ExitCode -in 0, 3010, 1641) {
            Start-Sleep -Milliseconds 800
            if (Test-Path -LiteralPath $AppExe) {
                Start-Process -FilePath $AppExe -WorkingDirectory (Split-Path -Parent $AppExe)
            }
        }
        """;
}
