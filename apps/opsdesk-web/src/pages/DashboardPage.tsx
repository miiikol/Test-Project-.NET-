import { useEffect, useMemo, useState } from 'react';
import { Button, Skeleton, SkeletonItem } from '@fluentui/react-components';
import {
  ArrowClockwise20Regular,
  CheckmarkCircle20Regular,
  ChevronRight20Regular,
  ClipboardTask20Regular,
  TicketDiagonal20Regular,
  Warning20Regular,
} from '@fluentui/react-icons';
import { useAuth } from '../auth';
import type { TicketDto } from '../api';
import { BarChart } from '../components/BarChart';
import { ApprovalRequiredBadge, PriorityBadge, StatusBadge } from '../components/Badges';
import { KpiCard } from '../components/KpiCard';
import { PageHeader } from '../components/PageHeader';
import { EmptyState, ErrorState, ListSkeleton, PageSkeleton } from '../components/States';
import { formatDateTime, formatRelative, roleLabel, userDisplay } from '../format';
import { useTickets, type LoadStatus } from '../hooks';
import { loadPendingApprovals, type PendingApprovalItem } from '../pending';
import { navigate, ticketPath } from '../router';

const STATUS_COLORS: Record<string, string> = {
  Open: '#c19c00',
  InProgress: '#0f6cbd',
  Closed: '#107c10',
};

const PRIORITY_COLORS: Record<string, string> = {
  High: '#c50f1f',
  Medium: '#d18d00',
  Low: '#7a7574',
};

export function DashboardPage() {
  const { user, isAdmin } = useAuth();
  const { status, tickets, error, reload } = useTickets();
  const [pendingStatus, setPendingStatus] = useState<LoadStatus>('loading');
  const [pendingItems, setPendingItems] = useState<PendingApprovalItem[]>([]);
  const [pendingError, setPendingError] = useState<unknown>(null);

  useEffect(() => {
    if (status !== 'ready') {
      return;
    }
    let active = true;
    setPendingStatus('loading');
    setPendingError(null);
    loadPendingApprovals(tickets)
      .then((items) => {
        if (active) {
          setPendingItems(items);
          setPendingStatus('ready');
        }
      })
      .catch((err: unknown) => {
        if (active) {
          setPendingError(err);
          setPendingStatus('error');
        }
      });
    return () => {
      active = false;
    };
  }, [status, tickets]);

  const summary = useMemo(() => {
    const highOpen = tickets
      .filter((ticket) => ticket.priority === 'High' && ticket.status !== 'Closed')
      .sort((a, b) => a.ticketNumber - b.ticketNumber);
    const requiredOpen = tickets.filter((ticket) => ticket.approvalRequired && ticket.status !== 'Closed');
    const closed = tickets.filter((ticket) => ticket.status === 'Closed');
    const recent = [...tickets]
      .sort((a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime())
      .slice(0, 5);
    const statusItems = (['Open', 'InProgress', 'Closed'] as const).map((key) => ({
      label: key === 'Open' ? '待处理' : key === 'InProgress' ? '处理中' : '已关闭',
      value: tickets.filter((ticket) => ticket.status === key).length,
      color: STATUS_COLORS[key],
    }));
    const priorityItems = (['High', 'Medium', 'Low'] as const).map((key) => ({
      label: key === 'High' ? '高' : key === 'Medium' ? '中' : '低',
      value: tickets.filter((ticket) => ticket.priority === key).length,
      color: PRIORITY_COLORS[key],
    }));
    return { highOpen, requiredOpen, closed, recent, statusItems, priorityItems };
  }, [tickets]);

  if (status === 'loading' && tickets.length === 0) {
    return (
      <div id="dashboard-page" data-testid="dashboard-page">
        <PageHeader title="仪表盘" subtitle="正在加载工单概览…" />
        <PageSkeleton />
      </div>
    );
  }

  if (status === 'error') {
    return (
      <div id="dashboard-page" data-testid="dashboard-page">
        <PageHeader title="仪表盘" subtitle="当前身份可见工单的闭环概览" />
        <ErrorState title="工单概览加载失败" error={error} onRetry={reload} />
      </div>
    );
  }

  const highIds = summary.highOpen.map((ticket) => `#${ticket.ticketNumber}`).join('、');
  const pendingSubtitle =
    pendingStatus === 'loading'
      ? '正在加载审批队列…'
      : pendingStatus === 'error'
        ? '审批队列加载失败'
        : `需审批未闭环 ${summary.requiredOpen.length} 条`;

  return (
    <div id="dashboard-page" data-testid="dashboard-page">
      <PageHeader
        title="仪表盘"
        subtitle={`${roleLabel(user?.role ?? '')}视角 · 当前可见 ${tickets.length} 条工单`}
        actions={
          <>
            <Button
              icon={<ArrowClockwise20Regular />}
              onClick={reload}
              disabled={status === 'loading'}
            >
              刷新
            </Button>
            <Button appearance="primary" onClick={() => navigate('/tickets')} icon={<TicketDiagonal20Regular />}>
              查看全部工单
            </Button>
          </>
        }
      />

      <section className="kpi-grid" aria-label="关键指标">
        <KpiCard
          testId="kpi-high"
          label="High 未闭环"
          value={summary.highOpen.length}
          subtitle={highIds ? `编号：${highIds}` : '无 High 未闭环工单'}
          icon={<Warning20Regular />}
          tone="danger"
        />
        <KpiCard
          testId="kpi-approval"
          label="待审批"
          value={pendingStatus === 'ready' ? pendingItems.length : '—'}
          subtitle={pendingSubtitle}
          icon={<ClipboardTask20Regular />}
          tone="warning"
        />
        <KpiCard
          testId="kpi-visible"
          label="可见工单"
          value={tickets.length}
          subtitle="按登录角色与部门范围"
          icon={<TicketDiagonal20Regular />}
          tone="brand"
        />
        <KpiCard
          testId="kpi-closed"
          label="已关闭"
          value={summary.closed.length}
          subtitle={tickets.length > 0 ? `占可见工单 ${Math.round((summary.closed.length / tickets.length) * 100)}%` : '暂无工单'}
          icon={<CheckmarkCircle20Regular />}
          tone="success"
        />
      </section>

      <section className="dashboard-grid">
        <div className="card">
          <div className="card-title">状态分布</div>
          <BarChart title="状态分布" items={summary.statusItems} />
        </div>
        <div className="card">
          <div className="card-title">优先级分布</div>
          <BarChart title="优先级分布" items={summary.priorityItems} />
        </div>
      </section>

      <section className="dashboard-grid">
        <div className="card">
          <div className="card-head">
            <div>
              <div className="card-title">待审批队列</div>
              <div className="card-subtitle">High 工单需 Admin 审批通过后才能关闭</div>
            </div>
            {isAdmin ? (
              <Button
                appearance="subtle"
                icon={<ChevronRight20Regular />}
                iconPosition="after"
                onClick={() => navigate('/approvals')}
                data-testid="dashboard-open-approvals"
              >
                前往审批队列
              </Button>
            ) : null}
          </div>

          <div data-testid="pending-approvals">
            {!isAdmin ? (
              <EmptyState
                title="审批操作仅 Admin 可用"
                description={`当前角色（${roleLabel(user?.role ?? '')}）可查看工单与审批记录，但不能审批、关闭或重开。`}
                icon={<ClipboardTask20Regular />}
              />
            ) : pendingStatus === 'loading' ? (
              <ListSkeleton rows={3} />
            ) : pendingStatus === 'error' ? (
              <ErrorState title="待审批队列加载失败" error={pendingError} onRetry={reload} />
            ) : pendingItems.length === 0 ? (
              <EmptyState
                title="暂无待审批工单"
                description="所有需审批工单的审批均已处理。"
                icon={<CheckmarkCircle20Regular />}
              />
            ) : (
              <div className="pending-list">
                {pendingItems.slice(0, 5).map(({ detail, approval }) => (
                  <a
                    key={detail.ticket.id}
                    className="pending-item"
                    href={`#${ticketPath(detail.ticket.id)}`}
                    data-testid={`pending-item-${detail.ticket.ticketNumber}`}
                  >
                    <div className="pending-item-main">
                      <div className="pending-item-title">
                        <span className="ticket-no">#{detail.ticket.ticketNumber}</span>
                        <span>{detail.ticket.title}</span>
                      </div>
                      <div className="pending-item-meta">
                        报修人 {userDisplay(detail.ticket.requester)} · 设备 {detail.ticket.device} · 发起于{' '}
                        {formatDateTime(approval.createdAt)}
                      </div>
                    </div>
                    <div className="pending-item-badges">
                      <PriorityBadge priority={detail.ticket.priority} />
                      <StatusBadge status={detail.ticket.status} />
                    </div>
                  </a>
                ))}
              </div>
            )}
          </div>
        </div>

        <div className="card">
          <div className="card-head">
            <div>
              <div className="card-title">近期工单</div>
              <div className="card-subtitle">按创建时间倒序，最多 5 条</div>
            </div>
          </div>
          <div data-testid="recent-tickets">
            {summary.recent.length === 0 ? (
              <EmptyState title="暂无可见工单" description="当前角色范围内还没有工单。" />
            ) : (
              <div className="recent-list">
                {summary.recent.map((ticket: TicketDto) => (
                  <a
                    key={ticket.id}
                    className="recent-item"
                    href={`#${ticketPath(ticket.id)}`}
                  >
                    <div className="recent-item-main">
                      <div className="recent-item-title">
                        <span className="ticket-no">#{ticket.ticketNumber}</span>
                        <span>{ticket.title}</span>
                        <ApprovalRequiredBadge required={ticket.approvalRequired} closed={ticket.status === 'Closed'} />
                      </div>
                      <div className="recent-item-meta">
                        {ticket.device} · {ticket.department} · {ticket.requester.name}
                      </div>
                    </div>
                    <div className="recent-item-side">
                      <div className="recent-item-badges">
                        <StatusBadge status={ticket.status} />
                        <PriorityBadge priority={ticket.priority} />
                      </div>
                      <div className="recent-item-time">{formatRelative(ticket.createdAt)}</div>
                    </div>
                  </a>
                ))}
              </div>
            )}
          </div>
        </div>
      </section>

      {status === 'loading' ? (
        <div className="inline-refreshing">
          <Skeleton>
            <SkeletonItem size={14} />
          </Skeleton>
        </div>
      ) : null}
    </div>
  );
}
