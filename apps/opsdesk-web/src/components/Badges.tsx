import { Badge, type BadgeProps } from '@fluentui/react-components';
import type { ApprovalDecision, TicketPriority, TicketStatus } from '../api';
import { DECISION_LABELS, PRIORITY_LABELS, STATUS_LABELS } from '../format';

const STATUS_COLORS: Record<TicketStatus, BadgeProps['color']> = {
  Open: 'warning',
  InProgress: 'brand',
  Closed: 'success',
};

const PRIORITY_COLORS: Record<TicketPriority, BadgeProps['color']> = {
  High: 'danger',
  Medium: 'warning',
  Low: 'subtle',
};

const DECISION_COLORS: Record<ApprovalDecision, BadgeProps['color']> = {
  Pending: 'warning',
  Approved: 'success',
  Rejected: 'danger',
  Cancelled: 'subtle',
};

export function StatusBadge({ status }: { status: TicketStatus }) {
  return (
    <Badge appearance="tint" color={STATUS_COLORS[status]} shape="rounded" size="small" title={status}>
      {STATUS_LABELS[status]}
    </Badge>
  );
}

export function PriorityBadge({ priority }: { priority: TicketPriority }) {
  return (
    <Badge appearance="tint" color={PRIORITY_COLORS[priority]} shape="rounded" size="small" title={priority}>
      {PRIORITY_LABELS[priority]}优先级
    </Badge>
  );
}

export function DecisionBadge({ decision }: { decision: ApprovalDecision }) {
  return (
    <Badge appearance="tint" color={DECISION_COLORS[decision]} shape="rounded" size="small" title={decision}>
      {DECISION_LABELS[decision]}
    </Badge>
  );
}

export function ApprovalRequiredBadge({ required, closed }: { required: boolean; closed: boolean }) {
  if (!required || closed) {
    return null;
  }
  return (
    <Badge appearance="outline" color="warning" shape="rounded" size="small">
      需审批
    </Badge>
  );
}

export function CodeBadge({ code }: { code: string }) {
  return (
    <span className="code-chip" title={code}>
      {code}
    </span>
  );
}
