using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Maintenance.Api.Graph;
using Xunit;

namespace Maintenance.Api.Tests.Graph;

public sealed class RetryAfterHandlerTests
{
    [Fact]
    public async Task TooManyRequests_WithRetryAfter_RetriesOnceThenSucceeds()
    {
        var delays = new List<TimeSpan>();
        var inner = new SequenceHandler(
            () => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero) },
            },
            () => new HttpResponseMessage(HttpStatusCode.OK));

        using var client = CreateClient(inner, maxRetries: 2, delays);

        var response = await client.GetAsync("/v1.0/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, inner.Attempts);
        Assert.Equal(new[] { TimeSpan.Zero }, delays);
    }

    [Fact]
    public async Task ServiceUnavailable_WithoutRetryAfter_UsesExponentialBackoff()
    {
        var delays = new List<TimeSpan>();
        var inner = new SequenceHandler(
            () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(HttpStatusCode.OK));

        using var client = CreateClient(inner, maxRetries: 2, delays, baseDelay: TimeSpan.FromSeconds(1));

        var response = await client.GetAsync("/v1.0/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, inner.Attempts);
        Assert.Equal(new[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2) }, delays);
    }

    [Fact]
    public async Task RetriesExhausted_ReturnsLastResponse()
    {
        var delays = new List<TimeSpan>();
        var inner = new SequenceHandler(() => new HttpResponseMessage(HttpStatusCode.TooManyRequests));

        using var client = CreateClient(inner, maxRetries: 2, delays);

        var response = await client.GetAsync("/v1.0/me");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(3, inner.Attempts);
        Assert.Equal(2, delays.Count);
    }

    [Fact]
    public async Task NonTransientStatus_IsNotRetried()
    {
        var delays = new List<TimeSpan>();
        var inner = new SequenceHandler(() => new HttpResponseMessage(HttpStatusCode.BadRequest));

        using var client = CreateClient(inner, maxRetries: 2, delays);

        var response = await client.GetAsync("/v1.0/me");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, inner.Attempts);
        Assert.Empty(delays);
    }

    [Fact]
    public async Task PostWithBody_IsRetriedWithSameBody()
    {
        var delays = new List<TimeSpan>();
        var inner = new SequenceHandler(
            () => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero) },
            },
            () => new HttpResponseMessage(HttpStatusCode.Accepted));

        using var client = CreateClient(inner, maxRetries: 2, delays);
        using var content = new StringContent(
            """{"message":{"subject":"重试测试"}}""",
            Encoding.UTF8,
            "application/json");

        var response = await client.PostAsync("/v1.0/users/u1/sendMail", content);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(2, inner.Attempts);
        Assert.All(inner.Requests, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("""{"message":{"subject":"重试测试"}}""", request.Body);
        });
    }

    private static HttpClient CreateClient(
        HttpMessageHandler inner,
        int maxRetries,
        List<TimeSpan> delays,
        TimeSpan? baseDelay = null) =>
        new(new RetryAfterHandler(
            inner,
            maxRetries: maxRetries,
            baseDelay: baseDelay,
            delay: (duration, _) =>
            {
                delays.Add(duration);
                return Task.CompletedTask;
            }))
        {
            BaseAddress = new Uri("https://graph.microsoft.com"),
        };

    private sealed class SequenceHandler(params Func<HttpResponseMessage>[] responses) : HttpMessageHandler
    {
        private int _attempts;

        public int Attempts => _attempts;

        public List<(HttpMethod Method, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add((
                request.Method,
                request.Content is null
                    ? string.Empty
                    : await request.Content.ReadAsStringAsync(cancellationToken)));

            var response = responses[Math.Min(_attempts, responses.Length - 1)]();
            _attempts++;
            return response;
        }
    }
}
