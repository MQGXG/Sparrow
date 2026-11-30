using System.IO.Compression;
using System.Security.Cryptography;

namespace Sparrow.App.Services.Components;

/// <summary>
/// 运行时组件的下载、校验与安装。
///
/// 安装目录是 <c>%LOCALAPPDATA%\Sparrow\components\{id}</c>，版本记在目录内的
/// <c>component.json</c> 里。装的过程先在旁边的 <c>{id}.staging-*</c> 解压、
/// 逐文件核对大小和 SHA-256，全部通过才换上去——失败时旧副本原封不动。
///
/// 和 <see cref="LocalModelManager"/> 的取舍不同：模型只校验「文件非空」，
/// 因为量化版本大小不稳定；组件是一份定死的包，哈希对不上就是坏包，必须拒绝。
/// </summary>
internal sealed class ComponentStore
{
    private const string ManifestFileName = "component.json";

    private readonly IAppLog _log;
    private readonly HttpClient _http;
    private readonly string _root;

    public ComponentStore(IAppLog log, string? root = null, HttpClient? http = null)
    {
        _log = log;
        _root = root ?? SparrowPaths.Components;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromHours(1) };
    }

    public string Root => _root;

    public string DirectoryFor(string componentId) => Path.Combine(_root, componentId);

    public bool IsInstalled(ComponentPackage package) => IsInstalled(package, out _);

    /// <summary>
    /// 是否已装且是最新版本。只看存在性和大小，不重算哈希：
    /// 调用点在启动和每次用之前，不能为了「万一被改过」去读几十 MB。
    /// </summary>
    public bool IsInstalled(ComponentPackage package, out string? reason)
    {
        var directory = DirectoryFor(package.Id);
        var manifest = Path.Combine(directory, ManifestFileName);

        if (!File.Exists(manifest))
        {
            reason = "未安装";
            return false;
        }

        var installed = ReadInstalledVersion(manifest);

        if (!string.Equals(installed, package.Version, StringComparison.Ordinal))
        {
            reason = installed is null
                ? "安装记录损坏"
                : $"已装版本 {installed}，需要 {package.Version}";
            return false;
        }

        foreach (var file in package.Files)
        {
            var path = Path.Combine(directory, file.Path);

            if (!File.Exists(path))
            {
                reason = $"缺少 {file.Path}";
                return false;
            }

            if (file.Size > 0 && new FileInfo(path).Length != file.Size)
            {
                reason = $"{file.Path} 大小不符";
                return false;
            }
        }

        reason = null;
        return true;
    }

    /// <summary>完整校验（重算每个文件的 SHA-256）。诊断和「修复」入口用。</summary>
    public bool Verify(ComponentPackage package, out string? error)
    {
        var directory = DirectoryFor(package.Id);

        if (!IsInstalled(package, out var reason))
        {
            error = reason;
            return false;
        }

        foreach (var file in package.Files)
        {
            var path = Path.Combine(directory, file.Path);

            if (!string.Equals(Sha256Of(path), file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                error = $"{file.Path} 校验和不符";
                return false;
            }
        }

        error = null;
        return true;
    }

    /// <summary>
    /// 确保组件可用，返回安装目录；失败返回 null 并写日志。
    ///
    /// 下载源按清单顺序尝试（镜像在前），第一个装成功的即止。
    /// </summary>
    public async Task<string?> EnsureAsync(
        ComponentPackage package,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (IsInstalled(package, out var reason))
            return DirectoryFor(package.Id);

        _log.Info($"组件「{package.Name}」{reason}，准备下载");

        if (!package.CanDownload)
        {
            _log.Warn($"组件「{package.Name}」没有配置下载源，请在 components.json 里补一条镜像地址");
            return null;
        }

        Directory.CreateDirectory(_root);

        var zip = Path.Combine(_root, package.Id + ".zip");

        foreach (var source in package.Sources)
        {
            try
            {
                if (!await DownloadAsync(source, zip, progress, cancellationToken))
                    continue;

                if (InstallFromZip(zip, package, out var error))
                {
                    _log.Info($"组件「{package.Name}」{package.Version} 已安装（{FormatSize(package.InstallBytes)}）");
                    return DirectoryFor(package.Id);
                }

                _log.Warn($"组件「{package.Name}」安装失败（{source}）：{error}");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _log.Warn($"组件「{package.Name}」下载失败（{source}）：{ex.Message}");
            }
            finally
            {
                TryDelete(zip);
            }
        }

        _log.Warn($"组件「{package.Name}」所有下载源都失败了");
        return null;
    }

    /// <summary>删除已装副本（包括残留的临时目录）。</summary>
    public bool Delete(string componentId)
    {
        var directory = DirectoryFor(componentId);

        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
                _log.Info($"已删除组件：{componentId}");
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn($"删除组件失败（{componentId}）：{ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 从本地 zip 安装。抽出来单独一个入口，测试不用联网也能覆盖
    /// 「校验失败不落地」「路径越界被拒绝」这些分支。
    /// </summary>
    internal bool InstallFromZip(string zipPath, ComponentPackage package, out string? error)
    {
        var directory = DirectoryFor(package.Id);
        var staging = Path.Combine(_root, $"{package.Id}.staging-{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(staging);

            using var zip = ZipFile.OpenRead(zipPath);

            // 拼出来的目标路径必须还在 staging 里，否则一个名字叫 "../x" 的
            // 条目就能写到组件目录外面。清单已经拦过一遍，这里按绝对路径再核一次。
            var stagingFull = Path.GetFullPath(staging).TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            foreach (var file in package.Files)
            {
                var entry = FindEntry(zip, file.Path);

                if (entry is null)
                {
                    error = $"压缩包里缺少 {file.Path}";
                    return false;
                }

                var destination = Path.GetFullPath(Path.Combine(staging, file.Path));

                if (!destination.StartsWith(stagingFull, StringComparison.OrdinalIgnoreCase))
                {
                    error = $"文件路径越界：{file.Path}";
                    return false;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: true);

                if (file.Size > 0 && new FileInfo(destination).Length != file.Size)
                {
                    error = $"{file.Path} 大小不符";
                    return false;
                }

                if (!string.Equals(Sha256Of(destination), file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    error = $"{file.Path} 校验和不符";
                    return false;
                }
            }

            File.WriteAllText(Path.Combine(staging, ManifestFileName), package.ToJson());

            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);

            Directory.Move(staging, directory);

            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            TryDeleteDirectory(staging);
        }
    }

    private static ZipArchiveEntry? FindEntry(ZipArchive zip, string relativePath)
    {
        var wanted = Normalize(relativePath);

        foreach (var entry in zip.Entries)
        {
            if (string.Equals(Normalize(entry.FullName), wanted, StringComparison.OrdinalIgnoreCase))
                return entry;
        }

        return null;
    }

    private static string Normalize(string path)
    {
        var normalized = path.Replace('\\', '/');

        while (normalized.StartsWith("./", StringComparison.Ordinal))
            normalized = normalized[2..];

        return normalized.TrimStart('/');
    }

    private async Task<bool> DownloadAsync(
        string url,
        string path,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var part = path + ".part";

        using var response = await _http.GetAsync(
            url,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _log.Warn($"组件下载返回 HTTP {(int)response.StatusCode}：{url}");
            return false;
        }

        var total = response.Content.Headers.ContentLength ?? 0;

        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var target = File.Create(part))
        {
            var buffer = new byte[81920];
            long written = 0;
            int read;

            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                written += read;

                if (total > 0)
                    progress?.Report((double)written / total);
            }
        }

        if (new FileInfo(part).Length == 0)
        {
            TryDelete(part);
            _log.Warn($"组件下载为空文件：{url}");
            return false;
        }

        File.Move(part, path, overwrite: true);
        progress?.Report(1);
        return true;
    }

    private static string? ReadInstalledVersion(string manifestPath)
    {
        try
        {
            var package = ComponentPackage.TryParse(File.ReadAllText(manifestPath), out _);
            return package?.Version;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Sha256Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string FormatSize(long bytes) =>
        bytes >= 1024L * 1024 ? $"{bytes / (1024.0 * 1024.0):0.#} MB" : $"{bytes / 1024.0:0.#} KB";

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 临时文件删不掉不影响结果，下次安装会覆盖
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 同上
        }
    }
}
