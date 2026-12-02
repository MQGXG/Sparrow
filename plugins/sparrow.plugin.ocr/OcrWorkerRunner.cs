using System.Diagnostics;
using System.Text;

namespace Sparrow.Plugin.Ocr;

/// <summary>
/// 打开一个 OCR worker 会话。
///
/// 批量识别必须复用同一个进程：模型初始化要 1-3 秒，每张图都重启 worker
/// 会让「批量」变成「一张图的时间 × 张数」。
/// 抽成接口是为了让批量逻辑能在测试里脱离真实模型运行。
/// </summary>
public interface IOcrWorkerRunner
{
    /// <param name="mode">worker 模式：<c>text</c> 文字识别 / <c>table</c> 表格结构。</param>
    Task<IOcrWorkerSession> StartAsync(
        string workerPath,
        string language,
        string mode,
        CancellationToken cancellationToken);
}

/// <summary>一个存活的 worker 进程；<see cref="RecognizeAsync"/> 可连续调用。</summary>
public interface IOcrWorkerSession : IAsyncDisposable
{
    /// <summary>识别一张图，返回 worker 的原始 JSON。失败抛 <see cref="OcrWorkerException"/>。</summary>
    Task<string> RecognizeAsync(ReadOnlyMemory<byte> image, CancellationToken cancellationToken);
}

/// <summary>worker 对某一张图返回了错误帧（图片坏、模型内部异常等）。</summary>
public sealed class OcrWorkerException : Exception
{
    public OcrWorkerException(string message) : base(message)
    {
    }

    public OcrWorkerException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>
/// 真实的子进程实现。
///
/// 协议（宿主与 worker 的唯一契约）：
///   args   = --language &lt;code&gt;（可选，默认 ch）+ --mode text|table（可选，默认 text）
///   stdin  = 重复的 [4 字节小端长度][图片字节]
///   stdout = 每帧一行 JSON：{ text, regions[...] } / { html } 或 { error }
///   关闭 stdin 后进程退出；exit 0 = 正常
/// </summary>
public sealed class ProcessOcrWorkerRunner : IOcrWorkerRunner
{
    public Task<IOcrWorkerSession> StartAsync(
        string workerPath,
        string language,
        string mode,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = workerPath,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("--language");
        startInfo.ArgumentList.Add(language);
        startInfo.ArgumentList.Add("--mode");
        startInfo.ArgumentList.Add(mode);

        // 组件目录由宿主通过 SPARROW_COMPONENTS_DIR 指定（用户可在设置里改）；
        // 没设时回落到默认位置。目录可能还没创建，照样传下去。
        var components = Environment.GetEnvironmentVariable("SPARROW_COMPONENTS_DIR");

        if (string.IsNullOrWhiteSpace(components))
        {
            components = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Sparrow",
                "components");
        }

        startInfo.Environment["SPARROW_COMPONENTS_DIR"] = components;

        var process = new Process { StartInfo = startInfo };

        if (!process.Start())
            throw new InvalidOperationException("无法启动 OCR worker");

        // 识别是用户主动等待的任务，但不必和前台抢资源：
        // 机器闲着时优先级不起作用；忙的时候让桌面/录制先拿到 CPU，
        // 代价只是 OCR 本身慢一点，不会改变识别结果。
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception)
        {
            // 权限不足或进程刚退出：设置失败不影响识别。
        }

        // stderr 必须持续读走，否则管道写满会让 worker 卡死。
        // 不挂调用方的取消令牌：会话可能被热池保留到下一次识别，
        // 提前取消会让 stderr 管道失去读者。
        var errorTask = process.StandardError.ReadToEndAsync();

        return Task.FromResult<IOcrWorkerSession>(new ProcessOcrWorkerSession(process, errorTask));
    }
}

internal sealed class ProcessOcrWorkerSession : IOcrWorkerSession
{
    private static readonly TimeSpan RecognizeTimeout = TimeSpan.FromSeconds(30);

    private readonly Process _process;
    private readonly Task<string> _errorTask;
    private bool _disposed;

    public ProcessOcrWorkerSession(Process process, Task<string> errorTask)
    {
        _process = process;
        _errorTask = errorTask;
    }

    /// <summary>worker 进程还活着；热池复用时先看这个，死了就不必再发一帧。</summary>
    public bool IsAlive
    {
        get
        {
            try
            {
                return !_process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }

    public async Task<string> RecognizeAsync(
        ReadOnlyMemory<byte> image,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RecognizeTimeout);

        try
        {
            var header = BitConverter.GetBytes(image.Length);

            try
            {
                await _process.StandardInput.BaseStream.WriteAsync(header, timeout.Token);
                await _process.StandardInput.BaseStream.WriteAsync(image, timeout.Token);
                await _process.StandardInput.BaseStream.FlushAsync(timeout.Token);
            }
            catch (IOException ex)
            {
                // worker 启动后立刻退出（典型：目标机缺 .NET 运行时）时，
                // 第一帧就写不进管道。原始异常只有「管道已结束」，
                // 必须把退出码和 stderr 带出来，否则日志会把缺运行时误报成 OCR 故障。
                throw new OcrWorkerException(await DescribeExitAsync(ex), ex);
            }

            // worker 每帧输出一行；JSON 是紧凑格式，不含换行。
            // 但 Paddle 原生层出错时会把 C++ 回溯直接写到 stdout（几十行），
            // 那不是协议的一部分，跳过直到拿到 JSON 帧或进程退出。
            for (var attempt = 0; attempt < 200; attempt++)
            {
                var line = await _process.StandardOutput.ReadLineAsync(timeout.Token);
                if (line is null)
                    throw new OcrWorkerException(await DescribeExitAsync(null));

                if (line.TrimStart().StartsWith('{'))
                    return line;
            }

            throw new OcrWorkerException("worker 输出里没有可解析的 JSON");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OcrWorkerException("OCR 超时（单张 30 秒）");
        }
        catch (IOException ex)
        {
            // 读 stdout 时管道断开（和写 stdin 失败同源），同样把 stderr 带出来
            throw new OcrWorkerException(await DescribeExitAsync(ex), ex);
        }
    }

    /// <summary>
    /// 进程已经不可用时，拼一条能直接定位原因的错误：退出码 + worker stderr。
    /// stderr 里通常有 apphost 的「You must install or update .NET」或原生层回溯。
    /// </summary>
    private async Task<string> DescribeExitAsync(Exception? cause)
    {
        // stderr 的 ReadToEndAsync 要等进程退出、管道关闭才完成；
        // 给一个短兜底，避免异常路径反过来被卡住。
        if (!_errorTask.IsCompleted)
            await Task.WhenAny(_errorTask, Task.Delay(TimeSpan.FromMilliseconds(500)));

        var stderr = _errorTask.IsCompletedSuccessfully ? _errorTask.Result.Trim() : string.Empty;
        var exitCode = SafeExitCode();

        var builder = new StringBuilder("worker 异常退出");

        if (exitCode is { } code)
            builder.Append("（退出码 ").Append(code).Append('）');

        if (stderr.Length > 0)
        {
            // Paddle 原生层出错时会打几十行回溯，日志只保留开头
            const int limit = 800;
            if (stderr.Length > limit)
                stderr = stderr[..limit] + "…";

            builder.Append("：").Append(stderr);
        }
        else if (cause is not null)
        {
            builder.Append("：").Append(cause.Message);
        }

        return builder.ToString();
    }

    private int? SafeExitCode()
    {
        try
        {
            return _process.HasExited ? _process.ExitCode : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;

        try
        {
            // 关闭 stdin = 告诉 worker 没有更多图了
            _process.StandardInput.Close();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await _process.WaitForExitAsync(timeout.Token);
        }
        catch (Exception)
        {
            // 退出慢或已被杀都不影响结果
        }

        if (!_process.HasExited)
        {
            try
            {
                _process.Kill(entireProcessTree: true);
            }
            catch (Exception)
            {
                // 进程已退出
            }
        }

        _process.Dispose();
    }
}
