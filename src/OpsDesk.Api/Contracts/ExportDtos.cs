namespace OpsDesk.Api.Contracts;

/// <summary>
/// Week20 CSV 导出契约（供 PAD/日报读取）：工单导出行的固定字段。
/// 前 8 列与 PAD 输入格式兼容，追加 department、approvalRequired 支持 KPI/审批分析。
/// </summary>
public sealed record TicketExportRow(
    int TicketId,
    string Title,
    string Device,
    string Status,
    string Priority,
    DateTime CreatedAt,
    DateTime? ClosedAt,
    string ClosedBy,
    string Department,
    bool ApprovalRequired);
