import { useEffect, useState, type ReactNode } from 'react';
import {
  Button,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Field,
  Textarea,
} from '@fluentui/react-components';
import {
  ArrowClockwise20Regular,
  ArrowLeft20Regular,
  ArrowSync20Regular,
  Checkmark20Regular,
  DismissCircle20Regular,
  LockClosed20Regular,
  Send20Regular,
} from '@fluentui/react-icons';
import { api, ApiError, type ApprovalDto, type TicketDto } from '../api';
import { useAuth } from '../auth';
import {
  ActionErrorBanner,
  EmptyState,
  ErrorState,
  ListSkeleton,
} from '../components/States';
import {
  ApprovalRequiredBadge,
  DecisionBadge,
  PriorityBadge,
  StatusBadge,
} from '../components/Badges';
import { describeError, type ErrorView } from '../errors';
import {
  ACTION_LABELS,
  formatDateTime,
  roleLabel,
  userDisplay,
} from '../format';
import { useTicketDetail } from '../hooks';
import { latestApproval } from '../pending';
import { navigate } from '../router';
import { useNotify } from '../toast';

type ActionKind = 'approve' | 'reject' | 'resubmit' | 'close' | 'reopen';

const ACTION_TITLES: Record<ActionKind, string> = {
  approve: '审批通过',
  reject: '审批驳回',
  resubmit: '重新发起审批',
  close: '关闭工单',
  reopen: '重开工单',
};

export function TicketDetailPage({ id }: { id: string }) {
  const { user, isAdmin } = useAuth();
  const notify = useNotify();
  const { status, detail, error, reload, updateDetail } = useTicketDetail(id);
  const [dialogKind, setDialogKind] = useState<ActionKind | null>(null);
  const [comment, setComment] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [actionError, setActionError] = useState<ErrorView | null>(null);

  useEffect(() => {
    setDialogKind(null);
    setComment('');
    setActionError(null);
  }, [id]);

  if (status === 'loading' && !detail) {
    return (
      <div id="ticket-detail-page" data-testid="ticket-detail-page">
        <div className="detail-nav">
          <Button appearance="subtle" icon={<ArrowLeft20Regular />} onClick={() => navigate('/tickets')}>
            返回工单列表
          </Button>
        </div>
        <div className="card">
          <ListSkeleton rows={4} />
        </div>
      </div>
    );
  }

  if (status === 'error' || !detail) {
    return (
      <div id="ticket-detail-page" data-testid="ticket-detail-page">
        <div className="detail-nav">
          <Button appearance="subtle" icon={<ArrowLeft20Regular />} onClick={() => navigate('/tickets')}>
            返回工单列表
          </Button>
        </div>
        <ErrorState title="工单详情加载失败" error={error} onRetry={reload} />
      </div>
    );
  }

  const ticket = detail.ticket;
  const approvals = detail.approvals ?? [];
  const history = detail.history ?? [];
  const latest = latestApproval(approvals);
  const closed = ticket.status === 'Closed';
  const pending = latest?.decision === 'Pending';
  const rejected = latest?.decision === 'Rejected';

  const approveDisabledReason = !isAdmin
    ? `当前角色（${roleLabel(user?.role ?? '')}）不能审批`
    : closed
      ? '工单已关闭，不能审批'
      : !latest
        ? '暂无待审批记录'
        : latest.decision === 'Approved'
          ? '最新审批已通过，无需重复审批'
          : latest.decision === 'Rejected'
            ? '最新审批已被驳回，可重新发起审批'
            : latest.decision === 'Cancelled'
              ? '审批已取消，无需处理'
              : '';
  const resubmitDisabledReason = !isAdmin
    ? `当前角色（${roleLabel(user?.role ?? '')}）不能重新发起审批`
    : closed
      ? '工单已关闭，不能重新发起审批'
      : !latest
        ? '暂无审批记录'
        : latest.decision !== 'Rejected'
          ? '仅最新审批为 Rejected 时可重新发起审批'
          : '';
  const closeDisabledReason = !isAdmin
    ? `当前角色（${roleLabel(user?.role ?? '')}）不能关闭工单`
    : closed
      ? '工单已关闭'
      : '';
  const reopenDisabledReason = !isAdmin
    ? `当前角色（${roleLabel(user?.role ?? '')}）不能重开工单`
    : !closed
      ? '仅已关闭工单可重开'
      : '';

  const approveEnabled = approveDisabledReason === '' && !submitting;
  const resubmitEnabled = resubmitDisabledReason === '' && !submitting;
  const closeEnabled = closeDisabledReason === '' && !submitting;
  const reopenEnabled = reopenDisabledReason === '' && !submitting;

  let actionHint: string;
  if (!isAdmin) {
    actionHint = `当前角色（${roleLabel(user?.role ?? '')}）为只读视角：审批通过/驳回、关闭、重开、重新发起审批仅 Admin 可用（按钮已禁用，悬停可查看原因）。`;
  } else if (closed) {
    actionHint = '工单已关闭：Admin 可重开；重开后 High 工单会自动新建 Pending 审批，需重新审批后才能再次关闭。';
  } else if (pending) {
    actionHint = '最新审批为待审批（Pending）：可审批通过/驳回；此时直接关闭会被服务端以 409 approval_pending 拦截。';
  } else if (rejected) {
    actionHint = '最新审批已驳回（Rejected）：可重新发起审批，或重新审批通过后再关闭；直接关闭会被 409 approval_rejected 拦截。';
  } else if (ticket.approvalRequired && latest?.decision === 'Approved') {
    actionHint = '最新审批已通过（Approved）：Admin 现在可以关闭工单。';
  } else if (ticket.approvalRequired && !latest) {
    actionHint = '缺少有效审批记录：直接关闭会被 409 approval_missing 拦截。';
  } else {
    actionHint = 'Admin 可关闭该工单；关闭后关键字段将锁定，可在需要时重开。';
  }

  function openDialog(kind: ActionKind) {
    setComment('');
    setActionError(null);
    setDialogKind(kind);
  }

  function closeDialog() {
    if (!submitting) {
      setDialogKind(null);
      setComment('');
    }
  }

  async function handleConfirm() {
    if (!dialogKind || !ticket || submitting) {
      return;
    }
    const kind = dialogKind;
    const actionLabel = ACTION_TITLES[kind];
    setSubmitting(true);
    setActionError(null);
    try {
      let result;
      switch (kind) {
        case 'approve':
          result = await api.decideApproval(ticket.id, 'Approved', comment, ticket.version);
          break;
        case 'reject':
          result = await api.decideApproval(ticket.id, 'Rejected', comment, ticket.version);
          break;
        case 'resubmit':
          result = await api.resubmitApproval(ticket.id);
          break;
        case 'close':
          result = await api.changeStatus(ticket.id, 'Closed', ticket.version);
          break;
        case 'reopen':
          result = await api.changeStatus(ticket.id, 'Open', ticket.version);
          break;
      }
      updateDetail(result);
      setDialogKind(null);
      setComment('');
      if (kind === 'close') {
        notify('关闭工单成功', `工单 #${ticket.ticketNumber} 状态 ${result.ticket.status}`);
      } else if (kind === 'reopen') {
        notify('重开工单成功', `工单 #${ticket.ticketNumber} 状态 ${result.ticket.status}（High 自动新建 Pending 重新审批）`);
      } else if (kind === 'approve') {
        notify('审批通过成功', `工单 #${ticket.ticketNumber} 审批已通过，可继续关闭`);
      } else if (kind === 'reject') {
        notify('审批驳回成功', `工单 #${ticket.ticketNumber} 审批已驳回`);
      } else {
        notify('已重新发起审批', `工单 #${ticket.ticketNumber} 新建 Pending 审批`);
      }
    } catch (err) {
      const view = describeError(err, `${actionLabel}失败`);
      setActionError(view);
      setDialogKind(null);
      setComment('');
      if (err instanceof ApiError && err.status === 409) {
        // 冲突时静默刷新版本/状态，避免继续用旧版本操作；错误提示保留。
        api
          .getTicket(ticket.id)
          .then((fresh) => updateDetail(fresh))
          .catch(() => undefined);
      }
    } finally {
      setSubmitting(false);
    }
  }

  const dialogTitle = dialogKind ? ACTION_TITLES[dialogKind] : '';
  const dialogDescription = dialogKind ? renderDialogDescription(dialogKind, ticket, latest) : null;
  const dialogConfirmLabel = dialogKind
    ? dialogKind === 'approve'
      ? '确认通过'
      : dialogKind === 'reject'
        ? '确认驳回'
        : dialogKind === 'resubmit'
          ? '重新发起'
          : dialogKind === 'close'
            ? '确认关闭'
            : '确认重开'
    : '';
  return (
    <div id="ticket-detail-page" data-testid="ticket-detail-page">
      <div className="detail-nav">
        <Button
          appearance="subtle"
          icon={<ArrowLeft20Regular />}
          onClick={() => navigate('/tickets')}
          data-testid="back-to-tickets"
        >
          返回工单列表
        </Button>
        <Button
          appearance="subtle"
          icon={<ArrowClockwise20Regular />}
          onClick={reload}
          disabled={status === 'loading'}
        >
          刷新
        </Button>
      </div>

      <section className="card detail-header">
        <div className="detail-title-row">
          <div>
            <div className="detail-kicker">工单 #{ticket.ticketNumber}</div>
            <h1 className="detail-title" data-testid="ticket-title">
              {ticket.title}
            </h1>
          </div>
          <div className="detail-badges">
            <StatusBadge status={ticket.status} />
            <PriorityBadge priority={ticket.priority} />
            <ApprovalRequiredBadge required={ticket.approvalRequired} closed={closed} />
            <span className="version-chip" title="当前乐观并发版本号">
              v{ticket.version}
            </span>
          </div>
        </div>

        <div className="kv-grid">
          <div className="kv-item">
            <div className="kv-label">设备</div>
            <div className="kv-value">{ticket.device}</div>
          </div>
          <div className="kv-item">
            <div className="kv-label">部门</div>
            <div className="kv-value">{ticket.department}</div>
          </div>
          <div className="kv-item">
            <div className="kv-label">报修人</div>
            <div className="kv-value">{userDisplay(ticket.requester)}</div>
          </div>
          <div className="kv-item">
            <div className="kv-label">负责人</div>
            <div className="kv-value">{ticket.assignee ? userDisplay(ticket.assignee) : '未分配'}</div>
          </div>
          <div className="kv-item">
            <div className="kv-label">创建时间</div>
            <div className="kv-value">{formatDateTime(ticket.createdAt)}</div>
          </div>
          <div className="kv-item">
            <div className="kv-label">关闭时间</div>
            <div className="kv-value">{formatDateTime(ticket.closedAt)}</div>
          </div>
          <div className="kv-item">
            <div className="kv-label">需要审批</div>
            <div className="kv-value">{ticket.approvalRequired ? '是（High + 未闭环）' : '否'}</div>
          </div>
          <div className="kv-item">
            <div className="kv-label">版本（Version）</div>
            <div className="kv-value">v{ticket.version}</div>
          </div>
          <div className="kv-item kv-item-wide">
            <div className="kv-label">工单 ID</div>
            <div className="kv-value mono">{ticket.id}</div>
          </div>
        </div>
      </section>

      <section className="card action-card">
        <div className="card-head">
          <div>
            <div className="card-title">审批与关闭操作</div>
            <div className="card-subtitle">High 工单审批 ↔ 关闭联动；失败时展示 409 子错误码</div>
          </div>
        </div>

        <div className="action-buttons" data-testid="detail-actions">
          <Button
            id="btn-approve"
            data-testid="btn-approve"
            appearance="primary"
            icon={<Checkmark20Regular />}
            disabled={!approveEnabled}
            title={approveDisabledReason || '审批通过'}
            onClick={() => openDialog('approve')}
          >
            审批通过
          </Button>
          <Button
            id="btn-reject"
            data-testid="btn-reject"
            appearance="outline"
            icon={<DismissCircle20Regular />}
            disabled={!approveEnabled}
            title={approveDisabledReason || '审批驳回'}
            onClick={() => openDialog('reject')}
          >
            审批驳回
          </Button>
          <Button
            id="btn-resubmit"
            data-testid="btn-resubmit"
            appearance="outline"
            icon={<Send20Regular />}
            disabled={!resubmitEnabled}
            title={resubmitDisabledReason || '重新发起审批'}
            onClick={() => openDialog('resubmit')}
          >
            重新发起审批
          </Button>
          <Button
            id="btn-close"
            data-testid="btn-close"
            appearance="primary"
            icon={<LockClosed20Regular />}
            disabled={!closeEnabled}
            title={closeDisabledReason || '关闭工单'}
            onClick={() => openDialog('close')}
          >
            关闭工单
          </Button>
          <Button
            id="btn-reopen"
            data-testid="btn-reopen"
            appearance="outline"
            icon={<ArrowSync20Regular />}
            disabled={!reopenEnabled}
            title={reopenDisabledReason || '重开工单'}
            onClick={() => openDialog('reopen')}
          >
            重开工单
          </Button>
        </div>

        <div className="action-hint" id="action-hint" data-testid="action-hint" aria-live="polite">
          {actionHint}
        </div>

        {actionError ? (
          <div className="action-error-wrap">
            <ActionErrorBanner view={actionError} onDismiss={() => setActionError(null)} testId="action-error" />
          </div>
        ) : null}
      </section>

      <div className="detail-grid">
        <section className="card" data-testid="approvals-list">
          <div className="card-head">
            <div>
              <div className="card-title">审批记录</div>
              <div className="card-subtitle">按创建时间升序；最新审批决定能否关闭</div>
            </div>
            <span className="count-chip">{approvals.length} 条</span>
          </div>
          {approvals.length === 0 ? (
            <EmptyState title="暂无审批记录" description="该工单未触发审批（仅 High + Open 工单需要审批）。" />
          ) : (
            <div className="record-list">
              {approvals.map((approval) => (
                <ApprovalRecord
                  key={approval.id}
                  approval={approval}
                  isLatest={latest?.id === approval.id}
                />
              ))}
            </div>
          )}
        </section>

        <section className="card" data-testid="history-timeline">
          <div className="card-head">
            <div>
              <div className="card-title">历史时间线</div>
              <div className="card-subtitle">创建、分配、状态变更、审批与关闭全程留痕</div>
            </div>
            <span className="count-chip">{history.length} 条</span>
          </div>
          {history.length === 0 ? (
            <EmptyState title="暂无历史记录" />
          ) : (
            <ol className="timeline">
              {history.map((item) => (
                <li className="timeline-item" key={item.id}>
                  <span className={`timeline-dot timeline-dot-${item.action.toLowerCase()}`} aria-hidden="true" />
                  <div className="timeline-content">
                    <div className="timeline-head">
                      <span className="timeline-action">{ACTION_LABELS[item.action] ?? item.action}</span>
                      <span className="timeline-time">{formatDateTime(item.changedAt)}</span>
                    </div>
                    <div className="timeline-note">{item.note}</div>
                    <div className="timeline-by">
                      {item.changedBy ? userDisplay(item.changedBy) : '系统'}
                    </div>
                  </div>
                </li>
              ))}
            </ol>
          )}
        </section>
      </div>

      <Dialog
        open={dialogKind !== null}
        onOpenChange={(_, data) => {
          if (!data.open) {
            closeDialog();
          }
        }}
      >
        <DialogSurface data-testid="confirm-dialog">
          <DialogBody>
            <DialogTitle>{dialogTitle}</DialogTitle>
            <DialogContent>
              <div className="dialog-desc">{dialogDescription}</div>
              {(dialogKind === 'approve' || dialogKind === 'reject') && (
                <Field label="审批意见（可选）" className="dialog-field">
                  <Textarea
                    id="dialog-comment"
                    data-testid="dialog-comment"
                    value={comment}
                    onChange={(_, data) => setComment(data.value)}
                    placeholder={dialogKind === 'approve' ? '例如：已确认现场风险可控' : '例如：缺少停水/停电确认，请补充后重发'}
                    resize="vertical"
                    disabled={submitting}
                  />
                </Field>
              )}
            </DialogContent>
            <DialogActions>
              <Button appearance="secondary" onClick={closeDialog} disabled={submitting}>
                取消
              </Button>
              <Button
                id="dialog-confirm"
                data-testid="dialog-confirm"
                appearance="primary"
                onClick={handleConfirm}
                disabled={submitting}
                icon={submitting ? undefined : <Checkmark20Regular />}
              >
                {submitting ? '提交中…' : dialogConfirmLabel}
              </Button>
            </DialogActions>
          </DialogBody>
        </DialogSurface>
      </Dialog>
    </div>
  );
}

function ApprovalRecord({ approval, isLatest }: { approval: ApprovalDto; isLatest: boolean }) {
  return (
    <div className={`record-item${isLatest ? ' record-item-latest' : ''}`}>
      <div className="record-head">
        <div className="record-badges">
          <DecisionBadge decision={approval.decision} />
          {isLatest ? <span className="latest-tag">最新</span> : null}
        </div>
        <span className="record-time">{formatDateTime(approval.createdAt)}</span>
      </div>
      <div className="record-comment">{approval.comment || '（无意见）'}</div>
      <div className="record-meta">
        <span>审批人：{userDisplay(approval.approver)}</span>
        <span>
          决定时间：{approval.decidedAt ? formatDateTime(approval.decidedAt) : '待处理'}
        </span>
      </div>
    </div>
  );
}

function renderDialogDescription(
  kind: ActionKind,
  ticket: TicketDto,
  latest: ApprovalDto | null,
): ReactNode {
  switch (kind) {
    case 'approve':
      return (
        <>
          确认通过工单 <strong>#{ticket.ticketNumber}</strong> 的 High 审批？通过后 Admin 即可关闭该工单。
        </>
      );
    case 'reject':
      return (
        <>
          确认驳回工单 <strong>#{ticket.ticketNumber}</strong> 的审批？驳回后直接关闭会被 409{' '}
          <code>approval_rejected</code> 拦截，需要重新发起审批。
        </>
      );
    case 'resubmit':
      return (
        <>
          将为工单 <strong>#{ticket.ticketNumber}</strong> 创建一条新的 Pending 审批记录；旧审批保留作审计。
        </>
      );
    case 'close':
      return (
        <>
          <div>
            确认关闭工单 <strong>#{ticket.ticketNumber}</strong>？关闭后标题/设备/优先级/负责人将锁定。
          </div>
          {latest?.decision === 'Pending' ? (
            <div className="dialog-warn">
              最新审批仍为待审批（Pending）：此时关闭会被服务端以 409 <code>approval_pending</code> 拦截。
            </div>
          ) : latest?.decision === 'Rejected' ? (
            <div className="dialog-warn">
              最新审批已被驳回（Rejected）：此时关闭会被 409 <code>approval_rejected</code> 拦截。
            </div>
          ) : null}
        </>
      );
    case 'reopen':
      return (
        <>
          确认重开工单 <strong>#{ticket.ticketNumber}</strong>？重开后 <code>ClosedAt</code> 清空；High 工单会自动新建
          Pending 审批，需重新审批后才能再次关闭。
        </>
      );
  }
}
