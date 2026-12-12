namespace Maintenance.Api.SharePoint;

public sealed record SharePointSite(string Id, string WebUrl);

public sealed record SharePointDrive(string Id, string Name, string WebUrl);

public sealed record SharePointList(string Id, string Name, string WebUrl);

public sealed record SharePointUploadResult(string ItemId, string WebUrl, long Size);

/// <summary>写入 SharePoint 列表行的归档元数据。</summary>
public sealed record TicketArchiveMetadata(
    int TicketId,
    string Device,
    string ClosedBy,
    DateTimeOffset ClosedAt,
    string Status,
    int FileCount,
    string ArchiveUrl);

public sealed record TicketArchiveResult(string ListItemId, TicketArchiveMetadata Metadata);
