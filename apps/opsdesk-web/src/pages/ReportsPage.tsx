import { useMemo, useState } from 'react';
import { Button } from '@fluentui/react-components';
import {
  ArrowClockwise20Regular,
  ArrowDownload20Regular,
  DocumentBulletList20Regular,
  Open20Regular,
} from '@fluentui/react-icons';
import { api } from '../api';
import { useAuth } from '../auth';
import { PriorityBadge, StatusBadge, ApprovalRequiredBadge } from '../components/Badges';
import { PageHeader } from '../components/PageHeader';
import { ActionErrorBanner, EmptyState, ErrorState, ListSkeleton } from '../components/States';
import { describeError, type ErrorView } from '../errors';
import { formatDateTime, roleLabel } from '../format';
import { useTickets } from '../hooks';
import { ticketPath } from '../router';
import { useNotify } from '../toast';

const PAD_STEPS = [
  {
    title: '1. 生成全新导出（本地脚本）',
    code: 'powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1',
    description:
      '构建并启动 OpsDesk.Api（全新临时 DB，base 档 8 条种子）→ admin JWT 登录 → 导出 exports\\opsdesk-tickets.csv（10 列 / 8 行 / UTF-8 BOM）；PAD 对账请勿加 -RichDemo，默认导出后停止 API。',
  },
  {
    title: '2. 在 Power Automate Desktop 手动运行两条流',
    code: 'TicketDailyReport\nHighPriorityOpenTickets_Live',
    description:
      '两条流读取同一个 exports\\opsdesk-tickets.csv：日报流输出 6/2/2/2/3/5 + 6 行明细；高优先级流输出 high-priority-open-2026-12-13.csv（10 列 / 3 行：#1/#5/#7）并归档源文件。PAD 是桌面 GUI 流，需要人工在控制台运行。',
  },
  {
    title: '3. 自动校验输出',
    code: 'powershell -ExecutionPolicy Bypass -File scripts/verify-pad-live.ps1',
    description: '校验导出、日报、高优先级 CSV 与归档文件；全部通过时输出 PAD_LIVE: PASS。',
  },
];

export function ReportsPage() {
  const { user, isAdmin } = useAuth();
  const notify = useNotify();
  const { status, tickets, error, reload } = useTickets();
  const [exporting, setExporting] = useState(false);
  const [exportResult, setExportResult] = useState<{ fileName: string; size: number } | null>(null);
  const [exportError, setExportError] = useState<ErrorView | null>(null);

  const highOpen = useMemo(
    () =>
      tickets
        .filter((ticket) => ticket.priority === 'High' && ticket.status !== 'Closed')
        .sort((a, b) => a.ticketNumber - b.ticketNumber),
    [tickets],
  );

  const exportDisabledReason = !isAdmin
    ? `仅 Admin 可导出 CSV（当前角色：${roleLabel(user?.role ?? '')}，服务端会返回 403 forbidden）`
    : '';

  async function handleExport() {
    if (!isAdmin || exporting) {
      return;
    }
    setExporting(true);
    setExportError(null);
    try {
      const result = await api.exportTicketsCsv();
      setExportResult(result);
      notify('CSV 导出成功', `${result.fileName}（${(result.size / 1024).toFixed(1)} KB）`);
    } catch (err) {
      setExportError(describeError(err, '导出 CSV 失败'));
    } finally {
      setExporting(false);
    }
  }

  return (
    <div id="reports-page" data-testid="reports-page">
      <PageHeader
        title="导出与报表"
        subtitle="Admin 导出 CSV；查看 High + 未闭环清单与 PAD 实时导出演示步骤"
        actions={
          <Button icon={<ArrowClockwise20Regular />} onClick={reload} disabled={status === 'loading'}>
            刷新
          </Button>
        }
      />

      {status === 'loading' ? (
        <div className="card">
          <ListSkeleton rows={4} />
        </div>
      ) : status === 'error' ? (
        <ErrorState title="报表数据加载失败" error={error} onRetry={reload} />
      ) : (
        <>
          <section className="report-grid">
            <div className="card export-card">
              <div className="card-head">
                <div>
                  <div className="card-title">CSV 导出</div>
                  <div className="card-subtitle">固定 10 列契约 + UTF-8 BOM，PAD 按列名读取</div>
                </div>
                <span className="count-chip">仅 Admin</span>
              </div>

              <div className="export-body">
                <Button
                  id="btn-export-csv"
                  data-testid="btn-export-csv"
                  appearance="primary"
                  size="large"
                  icon={<ArrowDownload20Regular />}
                  disabled={!isAdmin || exporting}
                  title={exportDisabledReason || '导出全部工单 CSV'}
                  aria-describedby="export-hint"
                  onClick={handleExport}
                >
                  {exporting ? '正在导出…' : '导出 CSV'}
                </Button>
                <div className="action-hint" id="export-hint" data-testid="export-hint">
                  {isAdmin
                    ? `导出当前全部可见工单（Admin 当前可见 ${tickets.length} 条）为 opsdesk-tickets-<日期>.csv。PAD 对账使用 base 档 8 条基线，rich 档 24 条用于多角色演示。`
                    : `${exportDisabledReason}。`}
                </div>
                <div className="export-columns" aria-label="CSV 导出列">
                  ticketId, title, device, status, priority, createdAt, closedAt, closedBy, department, approvalRequired
                </div>
                {exportResult ? (
                  <div className="export-result" data-testid="export-result" role="status">
                    已导出 <strong>{exportResult.fileName}</strong>（{(exportResult.size / 1024).toFixed(1)} KB）
                    {exportResult.size > 0 ? ' — 已触发浏览器下载' : ''}
                  </div>
                ) : (
                  <div className="export-result export-result-idle" data-testid="export-result">
                    尚未导出。
                  </div>
                )}
                {exportError ? (
                  <div className="action-error-wrap">
                    <ActionErrorBanner
                      view={exportError}
                      onDismiss={() => setExportError(null)}
                      testId="export-error"
                    />
                  </div>
                ) : null}
              </div>
            </div>

            <div className="card high-open-card">
              <div className="card-head">
                <div>
                  <div className="card-title">High + 未闭环</div>
                  <div className="card-subtitle">口径：priority = High 且 status ≠ Closed（与 PAD 高优先级清单一致）</div>
                </div>
                <span className="count-chip" data-testid="high-open-count">
                  {highOpen.length} 条
                </span>
              </div>
              <div data-testid="high-open-list">
                {highOpen.length === 0 ? (
                  <EmptyState
                    title="没有 High + 未闭环工单"
                    description="当前角色范围内没有高优先级且未关闭的工单。"
                  />
                ) : (
                  <div className="high-open-list">
                    {highOpen.map((ticket) => (
                      <a
                        key={ticket.id}
                        className="high-open-item"
                        href={`#${ticketPath(ticket.id)}`}
                        data-testid={`high-open-item-${ticket.ticketNumber}`}
                      >
                        <div className="high-open-main">
                          <div className="high-open-title">
                            <span className="ticket-no">#{ticket.ticketNumber}</span>
                            <span>{ticket.title}</span>
                            <ApprovalRequiredBadge
                              required={ticket.approvalRequired}
                              closed={ticket.status === 'Closed'}
                            />
                          </div>
                          <div className="high-open-meta">
                            设备 {ticket.device} · 部门 {ticket.department} · 创建于 {formatDateTime(ticket.createdAt)}
                          </div>
                        </div>
                        <div className="high-open-badges">
                          <StatusBadge status={ticket.status} />
                          <PriorityBadge priority={ticket.priority} />
                        </div>
                      </a>
                    ))}
                  </div>
                )}
              </div>
              <div className="export-columns high-open-note">
                期望编号：{highOpen.length > 0 ? highOpen.map((t) => `#${t.ticketNumber}`).join('、') : '—'}
              </div>
            </div>
          </section>

          <section className="card pad-card" data-testid="pad-steps">
            <div className="card-head">
              <div>
                <div className="card-title">PAD 演示步骤</div>
                <div className="card-subtitle">
                  Power Automate Desktop 是 Windows 桌面 GUI 流：本页面只负责导出，不自动触发 PAD
                </div>
              </div>
              <a className="text-link" href="/demo.html">
                <Open20Regular aria-hidden="true" />
                <span>旧版工作台（保底）</span>
              </a>
            </div>

            <div className="pad-steps">
              {PAD_STEPS.map((step) => (
                <div className="pad-step" key={step.title}>
                  <div className="pad-step-title">
                    <DocumentBulletList20Regular aria-hidden="true" />
                    <span>{step.title}</span>
                  </div>
                  <pre className="pad-code">
                    <code>{step.code}</code>
                  </pre>
                  <div className="pad-step-desc">{step.description}</div>
                </div>
              ))}
            </div>
            <div className="action-hint">
              提示：数据可复现依赖全新种子库；在工作台审批/关闭/新建工单后导出内容会变化，做完整演示前请重新运行{' '}
              <code>scripts/run-local-demo.ps1</code>。
            </div>
          </section>
        </>
      )}
    </div>
  );
}
