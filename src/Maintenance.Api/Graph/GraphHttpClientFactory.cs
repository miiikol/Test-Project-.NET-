using Azure.Identity;

namespace Maintenance.Api.Graph;

internal static class GraphHttpClientFactory
{
    public const string BaseUrl = "https://graph.microsoft.com/v1.0/";

    public static HttpClient Create(GraphOptions options)
    {
        var credential = new ClientSecretCredential(options.TenantId, options.ClientId, options.ClientSecret);
        var handler = new GraphBearerTokenHandler(credential, options.Scopes)
        {
            InnerHandler = new RetryAfterHandler(new HttpClientHandler()),
        };

        return new HttpClient(handler)
        {
            BaseAddress = new Uri(BaseUrl),
            // 分片上传单块可能较慢，留出比普通调用更长的超时。
            Timeout = TimeSpan.FromSeconds(100),
        };
    }
}
