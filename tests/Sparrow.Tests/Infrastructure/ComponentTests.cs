using System.IO.Compression;
using System.Security.Cryptography;
using Sparrow.App;
using Sparrow.App.Services.Components;
using Shouldly;
using Xunit;

namespace Sparrow.Tests;

/// <summary>组件清单的校验，以及从压缩包安装时的安全与完整性检查。</summary>
public sealed class ComponentTests
{
    private const string ZipEntry = """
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
        var package = ComponentPackage.TryParse(ZipEntry, out var error);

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

    [Fact]
    public void 存储_安装_校验通过()
    {
        var root = NewRoot();

        try
        {
            var files = new[] { ("models/a.bin", Bytes(1024)), ("models/b.txt", Bytes(64)) };
            var package = PackageFor("v1", files);
            var zip = CreateZip(root, files);

            var store = new ComponentStore(new NullLog(), Path.Combine(root, "components"));

            store.InstallFromZip(zip, package, out var error).ShouldBeTrue(error);
            store.IsInstalled(package).ShouldBeTrue();
            store.Verify(package, out var verifyError).ShouldBeTrue(verifyError);

            // 版本写在那里，下次才能判断要不要重下
            File.Exists(Path.Combine(store.DirectoryFor(package.Id), "component.json")).ShouldBeTrue();
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void 存储_哈希不符_拒绝安装且不落地()
    {
        var root = NewRoot();

        try
        {
            var files = new[] { ("models/a.bin", Bytes(1024)) };
            var package = PackageFor("v1", files);
            var zip = CreateZip(root, [("models/a.bin", Bytes(1024, seed: 7))]);

            var store = new ComponentStore(new NullLog(), Path.Combine(root, "components"));

            store.InstallFromZip(zip, package, out var error).ShouldBeFalse();
            error.ShouldNotBeNull();
            store.IsInstalled(package).ShouldBeFalse();
            Directory.Exists(store.DirectoryFor(package.Id)).ShouldBeFalse();
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void 存储_大小不符_拒绝安装()
    {
        var root = NewRoot();

        try
        {
            var files = new[] { ("models/a.bin", Bytes(512)) };
            var package = PackageFor("v1", files);
            var zip = CreateZip(root, [("models/a.bin", Bytes(1024))]);

            var store = new ComponentStore(new NullLog(), Path.Combine(root, "components"));

            store.InstallFromZip(zip, package, out var error).ShouldBeFalse();
            error.ShouldNotBeNull();
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void 存储_压缩包缺文件_拒绝安装()
    {
        var root = NewRoot();

        try
        {
            var package = PackageFor("v1", [("models/a.bin", Bytes(16)), ("models/b.bin", Bytes(16))]);
            var zip = CreateZip(root, [("models/a.bin", Bytes(16))]);

            var store = new ComponentStore(new NullLog(), Path.Combine(root, "components"));

            store.InstallFromZip(zip, package, out var error).ShouldBeFalse();
            error.ShouldNotBeNull();
            error!.ShouldContain("b.bin");
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void 存储_压缩包里的多余文件被忽略()
    {
        var root = NewRoot();

        try
        {
            var package = PackageFor("v1", [("a.bin", Bytes(8))]);
            var zip = CreateZip(root, [("a.bin", Bytes(8)), ("extra/other.bin", Bytes(8))]);

            var store = new ComponentStore(new NullLog(), Path.Combine(root, "components"));

            store.InstallFromZip(zip, package, out var error).ShouldBeTrue(error);
            File.Exists(Path.Combine(store.DirectoryFor(package.Id), "extra", "other.bin")).ShouldBeFalse();
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void 存储_路径越界_拒绝安装()
    {
        var root = NewRoot();

        try
        {
            // 绕过清单校验直接构造：这一步守的是「清单被改坏」或压缩包条目名不一致
            var package = PackageFor("v1", [("a.bin", Bytes(8))]) with
            {
                Files = [new ComponentFile { Path = "../escaped.bin", Size = 8, Sha256 = Sha(Bytes(8)) }]
            };

            var zip = CreateZip(root, [("../escaped.bin", Bytes(8))]);
            var store = new ComponentStore(new NullLog(), Path.Combine(root, "components"));

            store.InstallFromZip(zip, package, out var error).ShouldBeFalse();
            error.ShouldNotBeNull();
            File.Exists(Path.Combine(root, "components", "escaped.bin")).ShouldBeFalse();
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void 存储_版本变化视为未安装()
    {
        var root = NewRoot();

        try
        {
            var files = new[] { ("a.bin", Bytes(8)) };
            var zip = CreateZip(root, files);
            var store = new ComponentStore(new NullLog(), Path.Combine(root, "components"));

            store.InstallFromZip(zip, PackageFor("v1", files), out _).ShouldBeTrue();

            var next = PackageFor("v2", files);
            store.IsInstalled(next, out var reason).ShouldBeFalse();
            reason.ShouldNotBeNull();
            reason!.ShouldContain("v1");
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void 存储_删除()
    {
        var root = NewRoot();

        try
        {
            var files = new[] { ("a.bin", Bytes(8)) };
            var zip = CreateZip(root, files);
            var store = new ComponentStore(new NullLog(), Path.Combine(root, "components"));
            var package = PackageFor("v1", files);

            store.InstallFromZip(zip, package, out _).ShouldBeTrue();
            store.Delete(package.Id).ShouldBeTrue();
            store.IsInstalled(package).ShouldBeFalse();
        }
        finally
        {
            Cleanup(root);
        }
    }

    private static string WithFile(string path, string sha = "0000000000000000000000000000000000000000000000000000000000000000") =>
        $$"""
          {
            "id": "demo",
            "version": "1",
            "files": [ { "path": "{{path}}", "size": 1, "sha256": "{{sha}}" } ]
          }
          """;

    private static ComponentPackage PackageFor(string version, (string Path, byte[] Content)[] files) => new()
    {
        Id = "test-component",
        Name = "测试组件",
        Version = version,
        Files = [.. files.Select(file => new ComponentFile
        {
            Path = file.Path,
            Size = file.Content.Length,
            Sha256 = Sha(file.Content)
        })]
    };

    private static string CreateZip(string directory, (string Path, byte[] Content)[] files)
    {
        var path = Path.Combine(directory, "component-" + Guid.NewGuid().ToString("N") + ".zip");

        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

        foreach (var (name, content) in files)
        {
            using var stream = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
            stream.Write(content);
        }

        return path;
    }

    /// <summary>确定性内容：同一组参数必须产出同一串字节，否则「哈希对不上」的测试会互相干扰。</summary>
    private static byte[] Bytes(int length, int seed = 1)
    {
        var buffer = new byte[length];

        for (var i = 0; i < length; i++)
            buffer[i] = (byte)(((i * 31) + (seed * 17)) & 0xFF);

        return buffer;
    }

    private static string Sha(byte[] content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    private static string NewRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "sparrow-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void Cleanup(string root)
    {
        try
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // 临时目录删不掉不影响测试结论
        }
    }

    private sealed class NullLog : IAppLog
    {
        public void Info(string message)
        {
        }

        public void Warn(string message)
        {
        }

        public void Error(string message, Exception? exception = null)
        {
        }
    }
}
