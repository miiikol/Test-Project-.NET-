import { useEffect, useMemo, useState } from 'react';
import { Button, Input } from '@fluentui/react-components';
import {
  ArrowClockwise20Regular,
  ChevronLeft20Regular,
  ChevronRight20Regular,
  Search20Regular,
  TicketDiagonal20Regular,
} from '@fluentui/react-icons';
import type { TicketDto, TicketPriority, TicketStatus } from '../api';
import { ApprovalRequiredBadge, PriorityBadge, StatusBadge } from '../components/Badges';
import { PageHeader } from '../components/PageHeader';
import { EmptyState, ErrorState, ListSkeleton } from '../components/States';
import { formatDateTime } from '../format';
import { useTickets } from '../hooks';
import { ticketPath } from '../router';

const PAGE_SIZE = 6;

type SortKey = 'number-asc' | 'number-desc' | 'created-desc' | 'created-asc' | 'priority' | 'status';

const STATUS_ORDER: Record<TicketStatus, number> = { Open: 0, InProgress: 1, Closed: 2 };
const PRIORITY_ORDER: Record<TicketPriority, number> = { High: 0, Medium: 1, Low: 2 };

export function TicketsPage() {
  const { status, tickets, error, reload } = useTickets();
  const [keyword, setKeyword] = useState('');
  const [statusFilter, setStatusFilter] = useState<'All' | TicketStatus>('All');
  const [priorityFilter, setPriorityFilter] = useState<'All' | TicketPriority>('All');
  const [departmentFilter, setDepartmentFilter] = useState<string>('All');
  const [sortKey, setSortKey] = useState<SortKey>('number-asc');
  const [page, setPage] = useState(1);

  useEffect(() => {
    setPage(1);
  }, [keyword, statusFilter, priorityFilter, departmentFilter, sortKey]);

  const departments = useMemo(
    () => Array.from(new Set(tickets.map((ticket) => ticket.department))).sort(),
    [tickets],
  );

  const filtered = useMemo(() => {
    const kw = keyword.trim().toLowerCase();
    const list = tickets.filter((ticket) => {
      if (statusFilter !== 'All' && ticket.status !== statusFilter) {
        return false;
      }
      if (priorityFilter !== 'All' && ticket.priority !== priorityFilter) {
        return false;
      }
      if (departmentFilter !== 'All' && ticket.department !== departmentFilter) {
        return false;
      }
      if (!kw) {
        return true;
      }
      const haystack = [
        `#${ticket.ticketNumber}`,
        String(ticket.ticketNumber),
        ticket.title,
        ticket.device,
        ticket.department,
        ticket.requester.name,
        ticket.requester.employeeNo,
        ticket.assignee?.name ?? '',
        ticket.assignee?.employeeNo ?? '',
      ]
        .join(' ')
        .toLowerCase();
      return haystack.includes(kw);
    });

    const sorted = [...list];
    sorted.sort((a, b) => {
      switch (sortKey) {
        case 'number-asc':
          return a.ticketNumber - b.ticketNumber;
        case 'number-desc':
          return b.ticketNumber - a.ticketNumber;
        case 'created-desc':
          return new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime();
        case 'created-asc':
          return new Date(a.createdAt).getTime() - new Date(b.createdAt).getTime();
        case 'priority':
          return PRIORITY_ORDER[a.priority] - PRIORITY_ORDER[b.priority] || a.ticketNumber - b.ticketNumber;
        case 'status':
          return STATUS_ORDER[a.status] - STATUS_ORDER[b.status] || a.ticketNumber - b.ticketNumber;
        default:
          return 0;
      }
    });
    return sorted;
  }, [tickets, keyword, statusFilter, priorityFilter, departmentFilter, sortKey]);

  const pageCount = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
  const currentPage = Math.min(page, pageCount);
  const pageItems: TicketDto[] = filtered.slice((currentPage - 1) * PAGE_SIZE, currentPage * PAGE_SIZE);
  const hasActiveFilters =
    keyword.trim().length > 0 ||
    statusFilter !== 'All' ||
    priorityFilter !== 'All' ||
    departmentFilter !== 'All' ||
    sortKey !== 'number-asc';

  function clearFilters() {
    setKeyword('');
    setStatusFilter('All');
    setPriorityFilter('All');
    setDepartmentFilter('All');
    setSortKey('number-asc');
  }

  return (
    <div id="tickets-page" data-testid="tickets-page">
      <PageHeader
        title="工单"
        subtitle="按角色范围展示可见工单；支持状态、优先级、部门与关键字筛选"
        actions={
          <Button icon={<ArrowClockwise20Regular />} onClick={reload} disabled={status === 'loading'}>
            刷新
          </Button>
        }
      />

      <div className="card filter-card">
        <div className="filter-bar">
          <div className="filter-search">
            <Input
              id="ticket-search"
              data-testid="ticket-search"
              value={keyword}
              onChange={(_, data) => setKeyword(data.value)}
              contentBefore={<Search20Regular />}
              placeholder="搜索工单号、标题、设备、报修人…"
              aria-label="搜索工单"
              disabled={status !== 'ready'}
            />
          </div>
          <label className="filter-field">
            <span>状态</span>
            <select
              id="filter-status"
              value={statusFilter}
              onChange={(event) => setStatusFilter(event.target.value as 'All' | TicketStatus)}
              disabled={status !== 'ready'}
            >
              <option value="All">全部状态</option>
              <option value="Open">待处理（Open）</option>
              <option value="InProgress">处理中（InProgress）</option>
              <option value="Closed">已关闭（Closed）</option>
            </select>
          </label>
          <label className="filter-field">
            <span>优先级</span>
            <select
              id="filter-priority"
              value={priorityFilter}
              onChange={(event) => setPriorityFilter(event.target.value as 'All' | TicketPriority)}
              disabled={status !== 'ready'}
            >
              <option value="All">全部优先级</option>
              <option value="High">高（High）</option>
              <option value="Medium">中（Medium）</option>
              <option value="Low">低（Low）</option>
            </select>
          </label>
          <label className="filter-field">
            <span>部门</span>
            <select
              id="filter-department"
              value={departmentFilter}
              onChange={(event) => setDepartmentFilter(event.target.value)}
              disabled={status !== 'ready'}
            >
              <option value="All">全部部门</option>
              {departments.map((department) => (
                <option key={department} value={department}>
                  {department}
                </option>
              ))}
            </select>
          </label>
          <label className="filter-field">
            <span>排序</span>
            <select
              id="sort-by"
              value={sortKey}
              onChange={(event) => setSortKey(event.target.value as SortKey)}
              disabled={status !== 'ready'}
            >
              <option value="number-asc">工单号升序</option>
              <option value="number-desc">工单号降序</option>
              <option value="created-desc">创建时间（最新优先）</option>
              <option value="created-asc">创建时间（最早优先）</option>
              <option value="priority">优先级（高→低）</option>
              <option value="status">状态（待处理→已关闭）</option>
            </select>
          </label>
          {hasActiveFilters ? (
            <Button appearance="subtle" onClick={clearFilters} data-testid="tickets-clear-filters">
              清除筛选
            </Button>
          ) : null}
        </div>
        <div className="filter-summary" data-testid="tickets-summary">
          {status === 'ready'
            ? `筛选结果 ${filtered.length} / 可见 ${tickets.length} 条${hasActiveFilters ? '（已应用筛选）' : ''}`
            : '正在加载…'}
        </div>
      </div>

      {status === 'loading' ? (
        <div className="card">
          <ListSkeleton rows={PAGE_SIZE} />
        </div>
      ) : status === 'error' ? (
        <ErrorState title="工单列表加载失败" error={error} onRetry={reload} />
      ) : tickets.length === 0 ? (
        <div className="card" data-testid="tickets-empty">
          <EmptyState
            icon={<TicketDiagonal20Regular />}
            title="当前身份没有可见工单"
            description="Employee 只看到自己创建的工单；Engineer 只看到本部门未闭环工单。"
          />
        </div>
      ) : filtered.length === 0 ? (
        <div className="card" data-testid="tickets-empty">
          <EmptyState
            icon={<Search20Regular />}
            title="没有符合条件的工单"
            description="尝试调整关键字或筛选条件。"
            action={
              <Button appearance="primary" onClick={clearFilters}>
                清除筛选
              </Button>
            }
          />
        </div>
      ) : (
        <div className="card table-card">
          <div className="table-scroll">
            <div className="ticket-table-inner">
              <div className="ticket-table-head" aria-hidden="true">
                <span>工单号</span>
                <span>标题 / 设备</span>
                <span>部门</span>
                <span>状态</span>
                <span>优先级</span>
                <span>报修人</span>
                <span>负责人</span>
                <span>创建时间</span>
              </div>
              <div className="ticket-rows">
                {pageItems.map((ticket) => (
                  <a
                    key={ticket.id}
                    className="ticket-row"
                    href={`#${ticketPath(ticket.id)}`}
                    data-testid={`ticket-row-${ticket.ticketNumber}`}
                  >
                    <span className="cell cell-num ticket-no">#{ticket.ticketNumber}</span>
                    <span className="cell cell-title">
                      <span className="row-title">
                        {ticket.title}
                        <ApprovalRequiredBadge
                          required={ticket.approvalRequired}
                          closed={ticket.status === 'Closed'}
                        />
                      </span>
                      <span className="row-sub">设备 {ticket.device}</span>
                    </span>
                    <span className="cell cell-dept" data-label="部门">
                      {ticket.department}
                    </span>
                    <span className="cell cell-status">
                      <StatusBadge status={ticket.status} />
                    </span>
                    <span className="cell cell-priority">
                      <PriorityBadge priority={ticket.priority} />
                    </span>
                    <span className="cell cell-requester" data-label="报修人">
                      {ticket.requester.name}
                    </span>
                    <span className="cell cell-assignee" data-label="负责人">
                      {ticket.assignee ? ticket.assignee.name : '未分配'}
                    </span>
                    <span className="cell cell-created" data-label="创建">
                      {formatDateTime(ticket.createdAt)}
                    </span>
                  </a>
                ))}
              </div>
            </div>
          </div>

          <div className="pagination" data-testid="tickets-pagination">
            <span className="pagination-info">
              第 {currentPage} / {pageCount} 页 · 共 {filtered.length} 条
            </span>
            <div className="pagination-actions">
              <Button
                appearance="subtle"
                icon={<ChevronLeft20Regular />}
                disabled={currentPage <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
                aria-label="上一页"
              >
                上一页
              </Button>
              <Button
                appearance="subtle"
                icon={<ChevronRight20Regular />}
                iconPosition="after"
                disabled={currentPage >= pageCount}
                onClick={() => setPage((p) => Math.min(pageCount, p + 1))}
                aria-label="下一页"
              >
                下一页
              </Button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
