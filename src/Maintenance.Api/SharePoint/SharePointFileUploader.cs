using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Maintenance.Api.SharePoint;

/// <summary>
/// 文档库文件上传：小于阈值走单次 PUT，超过阈值走 createUploadSession 分片。
/// 分片大小必须是 320 KiB 的整数倍（Graph 硬性要求）。
/// </summary>
public static class SharePointFileUploader
{
    public static async Task<SharePointUploadResult> UploadAsync(
        HttpClient http,
        string driveId,
        string filePath,
        byte[] content,
        long smallFileThresholdBytes,
        int chunkSizeBytes,
        string contentType = "application/octet-stream",
        CancellationToken ct = default)
    {
        if (chunkSizeBytes <= 0 || chunkSizeBytes % SharePointOptions.ChunkGranularity != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(chunkSizeBytes),
                "分片大小必须是 320 KiB 的正整数倍。");
        }

        var encodedPath = string.Join('/', filePath.Split('/').Select(Uri.EscapeDataString));
        var total = content.LongLength;

        if (total < smallFileThresholdBytes)
        {
            using var body = new ByteArrayContent(content);
            body.Headers.ContentType = new MediaTypeHeaderValue(contentType);

            using var response = await http.PutAsync(
                $"drives/{driveId}/root:/{encodedPath}:/content",
                body,
                ct);
            response.EnsureSuccessStatusCode();

            return await ParseResultAsync(response, total, ct);
        }

        var sessionPayload = new
        {
            item = new Dictionary<string, object?>
            {
                ["@microsoft.graph.conflictBehavior"] = "replace",
            },
        };

        using var sessionContent = JsonContent.Create(sessionPayload);
        using var sessionResponse = await http.PostAsync(
            $"drives/{driveId}/root:/{encodedPath}:/createUploadSession",
            sessionContent,
            ct);
        sessionResponse.EnsureSuccessStatusCode();

        using var sessionDocument = JsonDocument.Parse(await sessionResponse.Content.ReadAsStringAsync(ct));
        var uploadUrl = sessionDocument.RootElement.TryGetProperty("uploadUrl", out var uploadUrlElement)
            ? uploadUrlElement.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(uploadUrl))
        {
            throw new InvalidOperationException("createUploadSession 响应缺少 uploadUrl。");
        }

        SharePointUploadResult? result = null;

        for (long offset = 0; offset < total; offset += chunkSizeBytes)
        {
            var length = (int)Math.Min(chunkSizeBytes, total - offset);
            using var chunk = new ByteArrayContent(content, (int)offset, length);
            chunk.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            chunk.Headers.ContentRange = new ContentRangeHeaderValue(offset, offset + length - 1, total);

            using var response = await http.PutAsync(uploadUrl, chunk, ct);
            response.EnsureSuccessStatusCode();

            if (offset + length >= total)
            {
                result = await ParseResultAsync(response, total, ct);
            }
        }

        return result ?? throw new InvalidOperationException("分片上传未完成。");
    }

    private static async Task<SharePointUploadResult> ParseResultAsync(
        HttpResponseMessage response,
        long size,
        CancellationToken ct)
    {
        var payload = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrWhiteSpace(payload))
        {
            return new SharePointUploadResult(string.Empty, string.Empty, size);
        }

        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;

        return new SharePointUploadResult(
            root.TryGetProperty("id", out var idElement) ? idElement.GetString() ?? string.Empty : string.Empty,
            root.TryGetProperty("webUrl", out var webUrlElement) ? webUrlElement.GetString() ?? string.Empty : string.Empty,
            size);
    }
}
