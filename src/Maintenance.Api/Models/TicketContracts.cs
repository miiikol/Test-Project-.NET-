namespace Maintenance.Api.Models;

public sealed class CreateTicketRequest
{
    public string Title { get; set; } = string.Empty;

    public string Device { get; set; } = string.Empty;
}
