namespace Maintenance.Api.Models;

public sealed record Ticket(int Id, string Title, string Device, string Status, DateTime CreatedAt);

public static class TicketStatuses
{
    public const string Open = "Open";
    public const string InProgress = "InProgress";
    public const string Closed = "Closed";

    public static readonly IReadOnlyList<string> All = [Open, InProgress, Closed];

    public static bool IsValid(string status) =>
        All.Any(s => s.Equals(status, StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string status) =>
        All.First(s => s.Equals(status, StringComparison.OrdinalIgnoreCase));
}
