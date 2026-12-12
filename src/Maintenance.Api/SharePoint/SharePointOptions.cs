namespace Maintenance.Api.SharePoint;

/// <summary>
/// SharePoint 归档配置。默认关闭；真实建库/上传/检索需要 M365 租户。
/// </summary>
public sealed class SharePointOptions
{
    public const string SectionName = "SharePoint";

    /// <summary>Graph 分片上传要求分片大小是 320 KiB 的整数倍。</summary>
    public const int ChunkGranularity = 320 * 1024;

    public bool Enabled { get; set; }

    /// <summary>形如 contoso.sharepoint.com,{siteCollectionId},{webId}；与 Hostname/Path 二选一。</summary>
    public string SiteId { get; set; } = string.Empty;

    public string SiteHostname { get; set; } = string.Empty;

    public string SitePath { get; set; } = string.Empty;

    /// <summary>文档库名称，空表示使用第一个文档库。</summary>
    public string DriveName { get; set; } = "Documents";

    public string ListName { get; set; } = "TicketArchives";

    /// <summary>归档 HTML 在文档库中的目录。</summary>
    public string ArchiveFolder { get; set; } = "TicketArchives";

    /// <summary>小于该阈值走单次 PUT，否则走 createUploadSession 分片。</summary>
    public long SmallFileThresholdBytes { get; set; } = 4 * 1024 * 1024;

    public int ChunkSizeBytes { get; set; } = ChunkGranularity * 10;

    public bool HasRequiredConfiguration =>
        (!string.IsNullOrWhiteSpace(SiteId)
         || (!string.IsNullOrWhiteSpace(SiteHostname) && !string.IsNullOrWhiteSpace(SitePath)))
        && !string.IsNullOrWhiteSpace(ListName)
        && ChunkSizeBytes > 0
        && ChunkSizeBytes % ChunkGranularity == 0;
}
