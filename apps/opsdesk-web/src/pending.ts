import { api, type ApprovalDto, type TicketDetailDto, type TicketDto } from './api';
import { sortByPriorityOrder } from './format';

export interface PendingApprovalItem {
  detail: TicketDetailDto;
  approval: ApprovalDto;
}

export function latestApproval(approvals: ApprovalDto[]): ApprovalDto | null {
  if (approvals.length === 0) {
    return null;
  }
  return approvals.reduce((latest, current) =>
    new Date(current.createdAt).getTime() >= new Date(latest.createdAt).getTime() ? current : latest,
  );
}

/** 待审批队列：对可见且需审批未闭环的工单拉详情，取最新审批为 Pending 的记录。 */
export async function loadPendingApprovals(
  tickets: TicketDto[],
  signal?: AbortSignal,
): Promise<PendingApprovalItem[]> {
  const candidates = tickets.filter((ticket) => ticket.approvalRequired && ticket.status !== 'Closed');
  if (candidates.length === 0) {
    return [];
  }

  const details = await Promise.all(candidates.map((ticket) => api.getTicket(ticket.id, signal)));
  const items: PendingApprovalItem[] = [];
  for (const detail of details) {
    const latest = latestApproval(detail.approvals);
    if (latest && latest.decision === 'Pending') {
      items.push({ detail, approval: latest });
    }
  }

  items.sort((a, b) => {
    const byPriority = sortByPriorityOrder(a.detail.ticket.priority, b.detail.ticket.priority);
    if (byPriority !== 0) {
      return byPriority;
    }
    return new Date(a.approval.createdAt).getTime() - new Date(b.approval.createdAt).getTime();
  });
  return items;
}
