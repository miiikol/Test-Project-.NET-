using System.Net;

namespace Maintenance.Api.Graph;

/// <summary>
/// Graph 调用重试管道：429 / 503 时优先遵循 Retry-After，缺失时按指数退避，
/// 重试次数用尽后原样返回最后一次响应。
/// </summary>
public sealed class RetryAfterHandler : DelegatingHandler
{
    private readonly int _maxRetries;
    private readonly TimeSpan _baseDelay;
    private readonly TimeSpan _maxDelay;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public RetryAfterHandler(
        HttpMessageHandler innerHandler,
        int maxRetries = 2,
        TimeSpan? baseDelay = null,
        TimeSpan? maxDelay = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
        : base(innerHandler)
    {
        _maxRetries = Math.Max(0, maxRetries);
        _baseDelay = baseDelay ?? TimeSpan.FromSeconds(1);
        _maxDelay = maxDelay ?? TimeSpan.FromSeconds(30);
        _delay = delay ?? ((duration, token) => Task.Delay(duration, token));
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // 重试需要重发请求体，先缓冲，避免内容流被首次发送消费。
        byte[]? body = request.Content is null
            ? null
            : await request.Content.ReadAsByteArrayAsync(cancellationToken);

        for (var attempt = 0; ; attempt++)
        {
            var attemptRequest = attempt == 0 ? request : CloneRequest(request, body);
            HttpResponseMessage response;

            try
            {
                response = await base.SendAsync(attemptRequest, cancellationToken);
            }
            finally
            {
                // 首次请求由调用方持有，重试克隆由本处理器释放。
                if (attempt > 0)
                {
                    attemptRequest.Dispose();
                }
            }

            if (attempt >= _maxRetries || !IsTransient(response.StatusCode))
            {
                return response;
            }

            var wait = GetDelay(response, attempt);
            response.Dispose();
            await _delay(wait, cancellationToken);
        }
    }

    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable;

    private TimeSpan GetDelay(HttpResponseMessage response, int attempt)
    {
        var retryAfter = response.Headers.RetryAfter;
        var delay = retryAfter?.Delta
            ?? (retryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : (TimeSpan?)null)
            ?? TimeSpan.FromTicks(_baseDelay.Ticks * (1L << Math.Min(attempt, 10)));

        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        return delay > _maxDelay ? _maxDelay : delay;
    }

    private static HttpRequestMessage CloneRequest(HttpRequestMessage request, byte[]? body)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri)
        {
            Version = request.Version,
            VersionPolicy = request.VersionPolicy,
        };

        foreach (var header in request.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (body is not null)
        {
            clone.Content = new ByteArrayContent(body);
            foreach (var header in request.Content!.Headers)
            {
                clone.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return clone;
    }
}
