using System.Net;
using Shouldly;
using Sparrow.App.Plugins;
using Xunit;

namespace Sparrow.Tests;

/// <summary>
/// 宿主提供给插件的网络访问：默认关、关着时明确拒绝、只放行 HTTPS。
/// 这三条是「插件不得自己 new HttpClient」的前提。
/// </summary>
public sealed class HostHttpAccessTests
{
    [Fact]
    public void 默认跟随用户设置()
    {
        var enabled = false;
        var http = new HostHttpAccess(() => enabled);

        http.IsAvailable.ShouldBeFalse();

        // 设置是每次读取的：改开关立即生效，不需要重建
        enabled = true;
        http.IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public async Task 未开启时发送请求直接报错()
    {
        var http = new HostHttpAccess(() => false);

        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            http.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://example.com/a"), default));

        error.Message.ShouldContain("网络访问未启用");
    }

    [Theory]
    [InlineData("http://example.com/model.onnx")]
    [InlineData("ftp://example.com/model.onnx")]
    public async Task 拒绝非HTTPS(string url)
    {
        using var http = new HostHttpAccess(() => true, new HttpClient(new StubHandler()));

        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            http.SendAsync(new HttpRequestMessage(HttpMethod.Get, url), default));

        error.Message.ShouldContain("HTTPS");
    }

    [Fact]
    public async Task 开启后把请求交给共享连接池()
    {
        var handler = new StubHandler();
        using var http = new HostHttpAccess(() => true, new HttpClient(handler));

        using var response = await http.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "https://hf-mirror.com/model.onnx"),
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        handler.Requests.ShouldBe(1);
        handler.LastUri!.AbsoluteUri.ShouldBe("https://hf-mirror.com/model.onnx");
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public int Requests { get; private set; }

        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests++;
            LastUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
