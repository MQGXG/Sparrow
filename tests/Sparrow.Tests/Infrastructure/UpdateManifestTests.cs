using Shouldly;
using Sparrow.App.Services.Updates;
using Xunit;

namespace Sparrow.Tests;

/// <summary>更新清单解析、版本比较和更新源校验。</summary>
public sealed class UpdateManifestTests
{
    [Fact]
    public void 清单_解析_字段和大小写()
    {
        const string json = """
            {
              "version": "1.2.3",
              "installerUrl": "https://example.com/Sparrow-Setup-1.2.3.exe",
              "sha256": "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
              "size": 123,
              "notes": "修复一些问题",
              "publishedAt": "2026-11-29T00:00:00Z"
            }
            """;

        var manifest = UpdateManifest.TryParse(json);

        manifest.ShouldNotBeNull();
        manifest!.Version.ShouldBe("1.2.3");
        manifest.InstallerUrl.ShouldBe("https://example.com/Sparrow-Setup-1.2.3.exe");
        manifest.Sha256.ShouldBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        manifest.Size.ShouldBe(123);
        manifest.Notes.ShouldBe("修复一些问题");
        manifest.PublishedAt.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("""{"version":""}""")]
    public void 清单_拒绝_缺少版本或无效JSON(string json)
    {
        UpdateManifest.TryParse(json).ShouldBeNull();
    }

    [Theory]
    [InlineData("1.2.0", "1.1.9", true)]
    [InlineData("1.0", "1.0.0.0", false)]
    [InlineData("1.0.1", "1.0.0", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("0.9.9", "1.0.0", false)]
    public void 版本比较_只比较前三段(string candidate, string current, bool expected)
    {
        UpdateService.IsNewer(candidate, Version.Parse(current)).ShouldBe(expected);
    }

    [Theory]
    [InlineData("1.2.3-beta", false)]
    [InlineData("abc", false)]
    public void 版本比较_无效版本不算更新(string candidate, bool expected)
    {
        UpdateService.IsNewer(candidate, new Version(1, 0, 0)).ShouldBe(expected);
    }

    [Theory]
    [InlineData("https://example.com/update.json", true)]
    [InlineData("http://example.com/update.json", false)]
    [InlineData("http://localhost:8080/update.json", true)]
    [InlineData("http://127.0.0.1/update.json", true)]
    [InlineData("ftp://example.com/update.json", false)]
    [InlineData("not a url", false)]
    public void 更新源_只接受HTTPS和本机HTTP(string url, bool expected)
    {
        UpdateService.IsAllowedSource(url, out _).ShouldBe(expected);
    }

    [Fact]
    public async Task SHA256_按文件内容计算()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "sparrow-tests",
            Guid.NewGuid().ToString("N") + ".bin");

        var cancellationToken = TestContext.Current.CancellationToken;

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "abc", cancellationToken);

        try
        {
            var hash = await UpdateService.ComputeSha256Async(path, cancellationToken);

            hash.ShouldBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
