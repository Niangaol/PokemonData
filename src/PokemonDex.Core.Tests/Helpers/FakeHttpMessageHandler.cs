using System.Net;

namespace PokemonDex.Core.Tests.Helpers;

/// <summary>可注入的假 HttpMessageHandler：按 URL 路由返回预设响应（测试无网）。</summary>
public sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    /// <summary>按请求 URL 精确匹配的响应工厂。</summary>
    public Func<HttpRequestMessage, HttpResponseMessage>? Responder { get; set; }

    /// <summary>按请求 URL 返回异步响应工厂。</summary>
    public Func<HttpRequestMessage, Task<HttpResponseMessage>>? AsyncResponder { get; set; }

    /// <summary>抛出异常以模拟网络错误。</summary>
    public bool ThrowOnSend { get; set; }

    public int CallCount { get; private set; }
    public List<string> RequestedUrls { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        CallCount++;
        RequestedUrls.Add(request.RequestUri?.ToString() ?? "");

        if (ThrowOnSend)
            throw new HttpRequestException("模拟网络错误（connection refused）");

        if (AsyncResponder != null)
            return AsyncResponder(request);

        var response = Responder != null
            ? Responder(request)
            : new HttpResponseMessage(HttpStatusCode.NotFound);

        return Task.FromResult(response);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK)
        => new(status)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };

    public static HttpResponseMessage Bytes(byte[] bytes, HttpStatusCode status = HttpStatusCode.OK)
        => new(status)
        {
            Content = new ByteArrayContent(bytes)
        };

    public static HttpResponseMessage Throw(HttpRequestMessage _)
        => throw new HttpRequestException("模拟网络错误");
}
