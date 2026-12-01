using Shouldly;
using Sparrow.Plugin.Ocr;
using Xunit;

namespace Sparrow.Tests.Ocr;

/// <summary>
/// 公式模型的安装判定：只认「三个文件都在」，缺一个就算没装。
/// 真实下载要 120 MB，不在单测里跑；下载链路由手动验证覆盖。
/// </summary>
public sealed class FormulaModelInstallerTests
{
    [Fact]
    public void 空目录不算已安装()
    {
        var directory = NewDirectory();

        try
        {
            FormulaModelInstaller.IsInstalled(directory).ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void 缺一个文件不算已安装()
    {
        var directory = NewDirectory();

        try
        {
            File.WriteAllBytes(Path.Combine(directory, "encoder_model.onnx"), [1]);
            File.WriteAllBytes(Path.Combine(directory, "decoder_model.onnx"), [1]);

            FormulaModelInstaller.IsInstalled(directory).ShouldBeFalse();

            File.WriteAllBytes(Path.Combine(directory, "tokenizer.json"), [1]);

            FormulaModelInstaller.IsInstalled(directory).ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void 组件根目录跟随宿主注入的环境变量()
    {
        var original = Environment.GetEnvironmentVariable("SPARROW_COMPONENTS_DIR");

        try
        {
            Environment.SetEnvironmentVariable(
                "SPARROW_COMPONENTS_DIR", @"D:\CustomComponents");

            FormulaModelInstaller.Root.ShouldBe(@"D:\CustomComponents");
        }
        finally
        {
            Environment.SetEnvironmentVariable("SPARROW_COMPONENTS_DIR", original);
        }
    }

    private static string NewDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(), "sparrow-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
