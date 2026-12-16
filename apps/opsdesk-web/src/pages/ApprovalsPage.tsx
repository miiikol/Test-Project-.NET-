import { useCallback, useEffect, useState } from 'react';
import { Button, Field, Textarea } from '@fluentui/react-components';
import {
  ArrowClockwise20Regular,
  Checkmark20Regular,
  ClipboardTask20Regular,
  DismissCircle20Regular,
  ShieldTask20Regular,
} from '@fluentui/react-icons';
import { api, ApiError } from '../api';
import { useAuth } from '../auth';
import { ActionErrorBanner, EmptyState, ErrorState, ListSkeleton } from '../components/States';
import { PageHeader } from '../components/PageHeader';
import { ApprovalRequiredBadge, PriorityBadge, StatusBadge } from '../components/Badges';
import { describeError, type ErrorView } from '../errors';
import { formatDateTime, roleLabel, userDisplay } from '../format';
import type { LoadStatus } from '../hooks';
import { loadPendingApprovals, type PendingApprovalItem } from '../pending';
import { navigate, ticketPath } from '../router';
import { useNotify } from '../toast';

export function ApprovalsPage() {
  const { user, isAdmin } = useAuth();

  if (!isAdmin) {
    return (
      <div id="approvals-page" data-testid="approvals-page">
        <PageHeader title="审批队列" subtitle="Admin 专属：处理 High 工单待审批记录" />
        <div className="card">
          <EmptyState
            icon={<ShieldTask20Regular />}
            title="审批队列仅 Admin 可用"
            description={`当前角色（${roleLabel(user?.role ?? '')}）无法审批或关闭工单。请切换到 admin 账号体验审批闭环。`}
            action={
              <Button appearance="primary" onClick={() => navigate('/dashboard')}>
                返回仪表盘
              </Button>
            }
          />
        </div>
      </div>
    );
  }

  return <AdminApprovals />;
}

function AdminApprovals() {
  const notify = useNotify();
  const [status, setStatus] = useState<LoadStatus>('loading');
  const [items, setItems] = useState<PendingApprovalItem[]>([]);
  const [error, setError] = useState<unknown>(null);
  const [refreshing, setRefreshing] = useState(false);
  const [nonce, setNonce] = useState(0);
  const [comments, setComments] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState<{ id: string; decision: 'Approved' | 'Rejected' } | null>(null);
  const [actionError, setActionError] = useState<ErrorView | null>(null);

  const reload = useCallback(() => {
    setNonce((n) => n + 1);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    let active = true;
    setStatus((prev) => (prev === 'ready' ? 'ready' : 'loading'));
    setRefreshing(true);
    setError(null);
    api
      .getTickets(controller.signal)
      .then((tickets) => loadPendingApprovals(tickets, controller.signal))
      .then((next) => {
        if (active) {
          setItems(next);
          setStatus('ready');
          setRefreshing(false);
        }
      })
      .catch((err: unknown) => {
        if (!active || (err instanceof DOMException && err.name === 'AbortError')) {
          return;
        }
        setError(err);
        setStatus('error');
        setRefreshing(false);
      });
    return () => {
      active = false;
      controller.abort();
    };
  }, [nonce]);

  async function handleDecision(item: PendingApprovalItem, decision: 'Approved' | 'Rejected') {
    if (busy) {
      return;
    }
    const ticket = item.detail.ticket;
    setBusy({ id: ticket.id, decision });
    setActionError(null);
    try {
      await api.decideApproval(ticket.id, decision, comments[ticket.id] ?? '', ticket.version);
      notify(
        decision === 'Approved' ? '审批通过成功' : '审批驳回成功',
        `工单 #${ticket.ticketNumber} 审批已${decision === 'Approved' ? '通过，可继续关闭' : '驳回，需重新发起审批'}`,
      );
      setComments((prev) => {
        const next = { ...prev };
        delete next[ticket.id];
        return next;
      });
      setItems((prev) => prev.filter((x) => x.detail.ticket.id !== ticket.id));
      reload();
    } catch (err) {
      setActionError(describeError(err, '审批操作失败'));
      if (err instanceof ApiError && err.status === 409) {
        reload();
      }
    } finally {
      setBusy(null);
    }
  }

  return (
    <div id="approvals-page" data-testid="approvals-page">
      <PageHeader
        title="审批队列"
        subtitle="Admin 专属 · 只显示最新审批为 Pending 的未闭环工单；带意见通过或驳回后自动刷新"
        actions={
          <Button
            icon={<ArrowClockwise20Regular />}
            onClick={reload}
            disabled={refreshing || status === 'loading'}
            data-testid="approvals-refresh"
          >
            {refreshing ? '刷新中…' : '刷新'}
          </Button>
        }
      />

      {actionError ? (
        <div className="action-error-wrap">
          <ActionErrorBanner view={actionError} onDismiss={() => setActionError(null)} testId="approvals-error" />
        </div>
      ) : null}

      {status === 'loading' ? (
        <div className="card">
          <ListSkeleton rows={3} />
        </div>
      ) : status === 'error' ? (
        <ErrorState title="待审批队列加载失败" error={error} onRetry={reload} />
      ) : items.length === 0 ? (
        <div className="card" data-testid="approvals-empty">
          <EmptyState
            icon={<ClipboardTask20Regular />}
            title="暂无待审批工单"
            description="所有需审批工单的审批均已处理；可前往工单列表查看高优先级工单。"
            action={
              <Button appearance="primary" onClick={() => navigate('/tickets')}>
                查看工单列表
              </Button>
            }
          />
        </div>
      ) : (
        <>
          <div className="list-summary">
            待审批 <strong>{items.length}</strong> 条
            {refreshing ? ' · 刷新中…' : ''}
          </div>
          <div className="approval-list">
            {items.map(({ detail, approval }) => {
              const ticket = detail.ticket;
              const isBusy = busy?.id === ticket.id;
              const anyBusy = busy !== null;
              return (
                <article
                  className="card approval-card"
                  key={ticket.id}
                  data-testid={`approval-card-${ticket.ticketNumber}`}
                >
                  <div className="approval-card-head">
                    <div className="approval-card-title-wrap">
                      <div className="approval-card-title">
                        <span className="ticket-no">#{ticket.ticketNumber}</span>
                        <a className="approval-ticket-link" href={`#${ticketPath(ticket.id)}`}>
                          {ticket.title}
                        </a>
                      </div>
                      <div className="approval-card-meta">
                        设备 {ticket.device} · 部门 {ticket.department} · 报修人 {userDisplay(ticket.requester)}
                      </div>
                    </div>
                    <div className="approval-card-badges">
                      <StatusBadge status={ticket.status} />
                      <PriorityBadge priority={ticket.priority} />
                      <ApprovalRequiredBadge required={ticket.approvalRequired} closed={ticket.status === 'Closed'} />
                    </div>
                  </div>

                  <div className="approval-latest">
                    <div className="approval-latest-title">最新审批记录</div>
                    <div className="approval-latest-body">
                      <span>发起时间：{formatDateTime(approval.createdAt)}</span>
                      <span>审批人：{userDisplay(approval.approver)}</span>
                      <span>说明：{approval.comment || '—'}</span>
                    </div>
                  </div>

                  <Field label="审批意见（可选）" className="approval-comment-field">
                    <Textarea
                      id={`approval-comment-${ticket.ticketNumber}`}
                      data-testid={`approval-comment-${ticket.ticketNumber}`}
                      value={comments[ticket.id] ?? ''}
                      onChange={(_, data) => setComments((prev) => ({ ...prev, [ticket.id]: data.value }))}
                      placeholder="例如：已确认现场安全措施，同意关闭"
                      resize="vertical"
                      disabled={anyBusy}
                    />
                  </Field>

                  <div className="approval-card-actions">
                    <Button
                      id={`approval-approve-${ticket.ticketNumber}`}
                      data-testid={`approval-approve-${ticket.ticketNumber}`}
                      appearance="primary"
                      icon={<Checkmark20Regular />}
                      disabled={anyBusy}
                      onClick={() => handleDecision({ detail, approval }, 'Approved')}
                    >
                      {isBusy && busy?.decision === 'Approved' ? '通过中…' : '通过'}
                    </Button>
                    <Button
                      id={`approval-reject-${ticket.ticketNumber}`}
                      data-testid={`approval-reject-${ticket.ticketNumber}`}
                      appearance="outline"
                      icon={<DismissCircle20Regular />}
                      disabled={anyBusy}
                      onClick={() => handleDecision({ detail, approval }, 'Rejected')}
                    >
                      {isBusy && busy?.decision === 'Rejected' ? '驳回中…' : '驳回'}
                    </Button>
                    <Button
                      appearance="subtle"
                      onClick={() => navigate(ticketPath(ticket.id))}
                      disabled={anyBusy}
                    >
                      查看详情
                    </Button>
                  </div>
                </article>
              );
            })}
          </div>
        </>
      )}
    </div>
  );
}
