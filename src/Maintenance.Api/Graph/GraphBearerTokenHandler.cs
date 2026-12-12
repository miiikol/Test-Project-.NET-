using System.Net.Http.Headers;
using Azure.Core;

namespace Maintenance.Api.Graph;

/// <summary>
/// 为原始 Graph REST 请求（$batch、订阅、SharePoint）附加 Bearer 令牌。
/// </summary>
public sealed class GraphBearerTokenHandler(TokenCredential credential, string[] scopes) : DelegatingHandler
{
    private readonly TokenRequestContext _context = new(scopes);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var token = await credential.GetTokenAsync(_context, cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

        return await base.SendAsync(request, cancellationToken);
    }
}
