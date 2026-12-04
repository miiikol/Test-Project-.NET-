namespace Maintenance.Api.Infrastructure;

public sealed class TicketOptions
{
    public const string SectionName = "TicketOptions";

    public int DefaultPageSize { get; set; } = 10;

    public int MaxPageSize { get; set; } = 50;
}
