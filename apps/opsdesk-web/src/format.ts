import type { ApprovalDecision, HistoryAction, TicketPriority, TicketStatus, UserRole } from './api';

export const ROLE_LABELS: Record<string, string> = {
  Admin: '管理员',
  Engineer: '工程师',
  Employee: '员工',
};

export const ROLE_SCOPES: Record<string, string> = {
  Admin: 'Admin：可查看全部工单，并执行审批、关闭、重开与导出。',
  Engineer: 'Engineer：只看本部门未闭环工单，可分配/更新状态；审批与关闭仅 Admin 可用。',
  Employee: 'Employee：只看自己创建的工单，可维护标题/设备；审批与关闭仅 Admin 可用。',
};

export const STATUS_LABELS: Record<TicketStatus, string> = {
  Open: '待处理',
  InProgress: '处理中',
  Closed: '已关闭',
};

export const PRIORITY_LABELS: Record<TicketPriority, string> = {
  High: '高',
  Medium: '中',
  Low: '低',
};

export const DECISION_LABELS: Record<ApprovalDecision, string> = {
  Pending: '待审批',
  Approved: '已通过',
  Rejected: '已驳回',
  Cancelled: '已取消',
};

export const ACTION_LABELS: Record<HistoryAction, string> = {
  Created: '创建工单',
  Assigned: '分配负责人',
  StatusChanged: '状态变更',
  Commented: '备注/审批',
  Closed: '关闭工单',
};

export function roleLabel(role: string): string {
  return ROLE_LABELS[role] ?? role;
}

export function formatDateTime(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) {
    return String(value);
  }
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

export function formatRelative(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) {
    return String(value);
  }
  const diffMs = Date.now() - date.getTime();
  const diffMin = Math.floor(diffMs / 60000);
  if (diffMin < 1) {
    return '刚刚';
  }
  if (diffMin < 60) {
    return `${diffMin} 分钟前`;
  }
  const diffHour = Math.floor(diffMin / 60);
  if (diffHour < 24) {
    return `${diffHour} 小时前`;
  }
  const diffDay = Math.floor(diffHour / 24);
  if (diffDay < 30) {
    return `${diffDay} 天前`;
  }
  return formatDateTime(value);
}

export function userDisplay(user: { name: string; employeeNo: string } | null | undefined): string {
  if (!user) {
    return '未分配';
  }
  return `${user.name}（${user.employeeNo}）`;
}

export function isAdminRole(role: string | undefined): boolean {
  return role === 'Admin';
}

export function sortByPriorityOrder(a: TicketPriority, b: TicketPriority): number {
  const order: Record<TicketPriority, number> = { High: 0, Medium: 1, Low: 2 };
  return order[a] - order[b];
}

export function isKnownRole(value: string): value is UserRole {
  return value === 'Admin' || value === 'Engineer' || value === 'Employee';
}
