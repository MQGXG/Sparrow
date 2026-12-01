using System.Diagnostics;
using System.Text.Json;
using Shouldly;
using Xunit;

namespace Sparrow.Tests.Ocr;

/// <summary>
/// worker 的公式模式。
///
/// 真实推理要 120 MB 的模型（不进仓库），由手动验证覆盖；这里只守住错误路径：
/// 模型缺失时必须回一帧明确的错误，而不是静默退出或让宿主等超时。
/// </summary>
public sealed class FormulaWorkerTests
{
    // 1×1 PNG：公式模式在加载模型前就失败，图片内容不参与判断。
    private const string TinyPng =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

    [Fact]
    public async Task MissingModelReturnsAnErrorFrame()
    {
        var pluginDirectory = TestRepoPaths.PluginOutput("sparrow.plugin.ocr", "net10.0");
        var worker = Path.Combine(pluginDirectory, "worker", "Sparrow.Ocr.Worker.exe");

        File.Exists(worker).ShouldBeTrue($"OCR worker 没有构建：{worker}");

        var empty = Path.Combine(
            Path.GetTempPath(), "sparrow-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = worker,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            startInfo.ArgumentList.Add("--mode");
            startInfo.ArgumentList.Add("formula");
            startInfo.Environment["SPARROW_COMPONENTS_DIR"] = empty;

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("无法启动 OCR worker");

            var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            var png = Convert.FromBase64String(TinyPng);
            var token = TestContext.Current.CancellationToken;

            await process.StandardInput.BaseStream.WriteAsync(BitConverter.GetBytes(png.Length), token);
            await process.StandardInput.BaseStream.WriteAsync(png, token);
            await process.StandardInput.BaseStream.FlushAsync(token);

            var line = await process.StandardOutput.ReadLineAsync(token);
            line.ShouldNotBeNull();
            line.ShouldContain("\"error\"");

            using var document = JsonDocument.Parse(line);
            (document.RootElement.GetProperty("error").GetString() ?? string.Empty)
                .ShouldContain("公式识别模型");

            process.StandardInput.Close();
            await process.WaitForExitAsync(token);
            (await stderr).ShouldBeEmpty();
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
        }
    }
}
