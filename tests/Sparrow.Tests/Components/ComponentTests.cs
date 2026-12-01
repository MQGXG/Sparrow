using Sparrow.App.Services.Components;
using Shouldly;
using Xunit;

namespace Sparrow.Tests;

/// <summary>组件清单的解析与校验：字段、路径、哈希、ID、内置目录。</summary>
public sealed class ComponentTests
{
    private const string ManifestEntry = """
        {
          "id": "ocr-table",
          "name": "表格结构识别模型",
          "version": "slanet-v1",
          "files": [
            { "path": "models/table/labels.txt", "size": 626, "sha256": "fae00eee4307b52c12848a952ccf101ab9b085d597eb89fad0773997868d80a6" }
          ]
        }
        """;

    [Fact]
    public void 清单_解析_字段完整()
    {
        var package = ComponentPackage.TryParse(ManifestEntry, out var error);

        error.ShouldBeNull();
        package.ShouldNotBeNull();
        package!.Id.ShouldBe("ocr-table");
        package.Version.ShouldBe("slanet-v1");
        package.Files.Count.ShouldBe(1);
        package.InstallBytes.ShouldBe(626);
        package.CanDownload.ShouldBeFalse();
    }

    [Fact]
    public void 清单_允许注释和尾逗号()
    {
        const string json = """
            {
              // 这一行是注释
              "id": "demo",
              "version": "1",
              "files": [
                { "path": "a.bin", "size": 1, "sha256": "0000000000000000000000000000000000000000000000000000000000000000" },
              ],
            }
            """;

        ComponentPackage.TryParse(json, out var error).ShouldNotBeNull();
        error.ShouldBeNull();
    }

    [Theory]
    [InlineData("models/../evil.dll")]
    [InlineData("../evil.dll")]
    [InlineData("C:\\Windows\\evil.dll")]
    [InlineData("")]
    public void 清单_拒绝越界路径(string path)
    {
        var package = ComponentPackage.TryParse(WithFile(path), out var error);

        package.ShouldBeNull();
        error.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde")]
    public void 清单_拒绝不完整的哈希(string sha)
    {
        ComponentPackage.TryParse(WithFile("a.bin", sha), out var error).ShouldBeNull();
        error.ShouldNotBeNull();
    }

    [Fact]
    public void 清单_拒绝重复文件()
    {
        const string json = """
            {
              "id": "demo",
              "version": "1",
              "files": [
                { "path": "a.bin", "size": 1, "sha256": "0000000000000000000000000000000000000000000000000000000000000000" },
                { "path": "A.BIN", "size": 1, "sha256": "0000000000000000000000000000000000000000000000000000000000000000" }
              ]
            }
            """;

        ComponentPackage.TryParse(json, out var error).ShouldBeNull();
        error.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("Bad Id")]
    [InlineData("a/b")]
    public void 清单_拒绝非法组件ID(string id)
    {
        var json = $$"""
            { "id": "{{id}}", "version": "1", "files": [
              { "path": "a.bin", "size": 1, "sha256": "0000000000000000000000000000000000000000000000000000000000000000" } ] }
            """;

        ComponentPackage.TryParse(json, out var error).ShouldBeNull();
        error.ShouldNotBeNull();
    }

    [Fact]
    public void 清单_拒绝空文件列表()
    {
        ComponentPackage.TryParse("""{ "id": "demo", "version": "1", "files": [] }""", out var error).ShouldBeNull();
        error.ShouldNotBeNull();
    }

    [Fact]
    public void 清单_内置目录_包含表格模型()
    {
        // 顺带守住嵌入资源的名字：改文件名会在这里断掉。
        ComponentCatalog.Error.ShouldBeNull();

        var package = ComponentCatalog.Find("ocr-table");

        package.ShouldNotBeNull();
        package!.Files.Count.ShouldBe(3);
        package.InstallBytes.ShouldBe(315660 + 7666515 + 626);
    }

    private static string WithFile(string path, string sha = "0000000000000000000000000000000000000000000000000000000000000000") =>
        $$"""
          {
            "id": "demo",
            "version": "1",
            "files": [ { "path": "{{path}}", "size": 1, "sha256": "{{sha}}" } ]
          }
          """;
}
