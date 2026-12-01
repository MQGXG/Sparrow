using System.Security.Cryptography;
using Sparrow.Plugin.Sdk;

namespace Sparrow.Plugin.Ocr;

/// <summary>
/// 公式识别模型（Pix2Text MFR 1.5，约 120 MB）的下载与安装。
///
/// 三个文件按固定顺序下载到临时目录，**全部**大小与 SHA-256 校验通过后才整体
/// 替换正式目录——中途失败不会留下半个模型，已有的旧模型也保持可用。
///
/// 先连 hf-mirror，失败再连 huggingface；两个来源都失败才报错。
/// worker 通过 <c>SPARROW_COMPONENTS_DIR</c> 读同一个目录，这里和它对上。
/// </summary>
internal static class FormulaModelInstaller
{
    /// <summary>组件目录名，与 worker 的 FormulaModelDirectory 一致。</summary>
    internal const string Version = "formula-mfr-1.5";

    /// <summary>单次下载的总字节数；进度按它换算。</summary>
    internal static long TotalBytes => Files.Sum(file => file.Size);

    private static readonly (string Name, long Size, string Sha256)[] Files =
    [
        ("encoder_model.onnx", 87_510_770,
            "080a3f660f08bc9ebcacdd96e34be6b6400f8c7e62d7cd0dd8251badc37f610b"),
        ("decoder_model.onnx", 32_026_253,
            "917deb98e91a0453c5f234f58a0f32f9fb037de8527c7eb4ed394daf9e692f2a"),
        ("tokenizer.json", 113_168,
            "4ffbeb2143e6a38324bb6111b7a8109530d38a076a8439aa5777535f0a32758a"),
    ];

    private static readonly string[] Mirrors =
    [
        "https://hf-mirror.com/breezedeus/pix2text-mfr-1.5/resolve/1cef9f0bdcd6a4c63df7de1311fb0894593340cc/",
        "https://huggingface.co/breezedeus/pix2text-mfr-1.5/resolve/1cef9f0bdcd6a4c63df7de1311fb0894593340cc/",
    ];

    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>
    /// 组件根目录：优先用宿主注入的 <c>SPARROW_COMPONENTS_DIR</c>（用户可在设置里改），
    /// 没设时回落到 <c>%LOCALAPPDATA%\Sparrow\components</c>。
    /// </summary>
    public static string Root =>
        Environment.GetEnvironmentVariable("SPARROW_COMPONENTS_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Sparrow",
                "components");

    /// <summary>公式模型目录，与 worker 的解析规则一致。</summary>
    public static string Directory => Path.Combine(Root, Version);

    public static bool IsInstalled(string? directory = null)
    {
        var folder = directory ?? Directory;

        return Files.All(file => File.Exists(Path.Combine(folder, file.Name)));
    }

    /// <summary>
    /// 下载并安装；返回 null 表示成功，否则是给用户看的原因。
    /// 已安装时直接返回 null。
    /// </summary>
    /// <param name="root">组件根目录；默认 <see cref="Root"/>，测试可传临时目录。</param>
    public static async Task<string?> InstallAsync(
        IToolHost host,
        IProgress<ToolProgress>? progress,
        CancellationToken cancellationToken,
        string? root = null)
    {
        if (!host.Http.IsAvailable)
            return "网络访问已被关闭：请在设置里允许联网后再下载公式模型。";

        return await InstallCore(
            host.Http, progress, cancellationToken, root ?? Root);
    }

    /// <summary>只依赖 HTTP 的部分，便于用临时目录和假客户端验证下载链路。</summary>
    internal static async Task<string?> InstallCore(
        IHttpClientAccess http,
        IProgress<ToolProgress>? progress,
        CancellationToken cancellationToken,
        string componentsRoot)
    {
        await Gate.WaitAsync(cancellationToken);

        try
        {
            var target = Path.Combine(componentsRoot, Version);

            if (IsInstalled(target))
                return null;

            System.IO.Directory.CreateDirectory(componentsRoot);

            var staging = Path.Combine(componentsRoot, $"formula-staging-{Guid.NewGuid():N}");
            System.IO.Directory.CreateDirectory(staging);

            try
            {
                long completed = 0;

                foreach (var file in Files)
                {
                    var path = Path.Combine(staging, file.Name);
                    var error = await DownloadAsync(
                        http, file, path, completed, progress, cancellationToken);

                    if (error is not null)
                        return error;

                    completed += file.Size;
                    progress?.Report(new ToolProgress(
                        completed / (double)TotalBytes, $"{file.Name} 已就绪"));
                }

                // 三个文件都校验通过，才整体替换正式目录
                if (System.IO.Directory.Exists(target))
                {
                    try
                    {
                        System.IO.Directory.Delete(target, recursive: true);
                    }
                    catch (IOException)
                    {
                        return "旧模型正在使用中：关闭正在识别的窗口后重试。";
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return "没有权限替换旧模型：检查模型目录的访问权限。";
                    }
                }

                System.IO.Directory.Move(staging, target);
                return null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return $"公式模型安装失败：{ex.Message}";
            }
            finally
            {
                if (System.IO.Directory.Exists(staging))
                    System.IO.Directory.Delete(staging, recursive: true);
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>下载一个文件并校验；返回 null 表示成功。</summary>
    private static async Task<string?> DownloadAsync(
        IHttpClientAccess http,
        (string Name, long Size, string Sha256) file,
        string path,
        long completed,
        IProgress<ToolProgress>? progress,
        CancellationToken cancellationToken)
    {
        var lastError = "没有可用的下载地址";

        foreach (var mirror in Mirrors)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, mirror + file.Name);
                using var response = await http.SendAsync(request, cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    lastError = $"HTTP {(int)response.StatusCode}";
                    continue;
                }

                await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
                await using (var target = File.Create(path))
                {
                    var buffer = new byte[81920];
                    long received = 0;

                    while (true)
                    {
                        var read = await source.ReadAsync(buffer, cancellationToken);

                        if (read == 0)
                            break;

                        await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                        received += read;

                        progress?.Report(new ToolProgress(
                            (completed + received) / (double)TotalBytes,
                            $"下载 {file.Name}…"));
                    }
                }

                var size = new FileInfo(path).Length;

                if (size != file.Size)
                {
                    lastError = $"{file.Name} 大小不符（{size} / {file.Size}）";
                    File.Delete(path);
                    continue;
                }

                var hash = await ComputeSha256Async(path, cancellationToken);

                if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    lastError = $"{file.Name} 校验失败";
                    File.Delete(path);
                    continue;
                }

                return null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
            }
        }

        return $"下载 {file.Name} 失败：{lastError}";
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
