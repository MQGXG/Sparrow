using System.Net;
using Sparrow.Plugin.Sdk;

namespace Sparrow.App.Plugins;

/// <summary>
/// 宿主提供给插件的真实网络访问。
///
/// 网络默认关闭（本地优先）：<see cref="IsAvailable"/> 直接读用户设置，
/// 关掉时插件按契约返回 Unsupported，而不是静默失败。
/// 连接池、超时、协议限制都在这一层，插件只拿 <see cref="SendAsync"/>——
/// 这就是 SDK 里「插件不得自己 new HttpClient」的落点。
///
/// 只放行 HTTPS：模型下载源都是 https，http 既会被明文窃听，
/// 也容易被中间人替换成别的文件（虽然逐文件 SHA-256 仍会拦住）。
/// </summary>
internal sealed class HostHttpAccess : IHttpClientAccess, IDisposable
{
    private readonly Func<bool> _enabled;
    private readonly HttpClient _http;

    /// <param name="enabled">读用户设置：每次访问都重新读，改开关立即生效。</param>
    /// <param name="http">测试可注入带桩 handler 的实例。</param>
    public HostHttpAccess(Func<bool> enabled, HttpClient? http = null)
    {
        _enabled = enabled;

        _http = http ?? new HttpClient(new SocketsHttpHandler
        {
            // 连接池内的连接 10 分钟换一次，避免长连接被中间设备静默掐断
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            AutomaticDecompression = DecompressionMethods.All
        })
        {
            // 公式模型单个文件 87 MB；慢速网络下也要给足时间
            Timeout = TimeSpan.FromMinutes(30)
        };
    }

    public bool IsAvailable => _enabled();

    public Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (!IsAvailable)
            throw new InvalidOperationException(
                "网络访问未启用。插件应先检查 IToolHost.Http.IsAvailable。");

        var uri = request.RequestUri
            ?? throw new ArgumentException("请求缺少 URL。", nameof(request));

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"只允许 HTTPS 请求，收到：{uri.Scheme}://…");

        // 下载大文件必须边收边读：默认的 ResponseContentRead 会先把 87 MB 全读进内存
        return _http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    public void Dispose() => _http.Dispose();
}
