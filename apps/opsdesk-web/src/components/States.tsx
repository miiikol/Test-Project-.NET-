import type { ReactNode } from 'react';
import {
  Button,
  MessageBar,
  MessageBarActions,
  MessageBarBody,
  MessageBarTitle,
  Skeleton,
  SkeletonItem,
} from '@fluentui/react-components';
import { ArrowClockwise20Regular, ErrorCircle20Regular, Dismiss20Regular, Info20Regular } from '@fluentui/react-icons';
import { describeError, type ErrorView } from '../errors';

export function EmptyState({
  title,
  description,
  action,
  icon,
}: {
  title: string;
  description?: string;
  action?: ReactNode;
  icon?: ReactNode;
}) {
  return (
    <div className="empty-state" role="status">
      <div className="empty-state-icon">{icon ?? <Info20Regular />}</div>
      <div className="empty-state-title">{title}</div>
      {description ? <div className="empty-state-desc">{description}</div> : null}
      {action ? <div className="empty-state-action">{action}</div> : null}
    </div>
  );
}

export function ErrorState({
  title = '加载失败',
  error,
  onRetry,
}: {
  title?: string;
  error: unknown;
  onRetry?: () => void;
}) {
  const view = describeError(error, '加载数据失败');
  return (
    <div className="error-state" role="alert">
      <div className="error-state-icon">
        <ErrorCircle20Regular />
      </div>
      <div className="error-state-body">
        <div className="error-state-title">{title}</div>
        <div className="error-state-detail">
          {view.code ? <CodeChip code={view.code} /> : null}
          {view.code ? <span>{view.headline}：</span> : null}
          {view.detail}
        </div>
      </div>
      {onRetry ? (
        <Button appearance="primary" icon={<ArrowClockwise20Regular />} onClick={onRetry}>
          重试
        </Button>
      ) : null}
    </div>
  );
}

export function CodeChip({ code }: { code: string }) {
  return <span className="code-chip">{code}</span>;
}

export function ActionErrorBanner({
  view,
  onDismiss,
  testId,
}: {
  view: ErrorView;
  onDismiss?: () => void;
  testId?: string;
}) {
  return (
    <MessageBar intent="error" layout="multiline" data-testid={testId ?? 'action-error'}>
      <MessageBarBody>
        <MessageBarTitle>
          HTTP {view.status || '—'} · {view.headline}
          {view.code ? <CodeChip code={view.code} /> : null}
        </MessageBarTitle>
        {view.detail}
      </MessageBarBody>
      {onDismiss ? (
        <MessageBarActions>
          <Button
            appearance="transparent"
            aria-label="关闭错误提示"
            icon={<Dismiss20Regular />}
            onClick={onDismiss}
          />
        </MessageBarActions>
      ) : null}
    </MessageBar>
  );
}

export function ListSkeleton({ rows = 5 }: { rows?: number }) {
  return (
    <div className="skeleton-list" aria-busy="true" aria-label="加载中">
      {Array.from({ length: rows }).map((_, index) => (
        <div className="skeleton-row" key={index}>
          <Skeleton>
            <SkeletonItem shape="circle" size={32} />
          </Skeleton>
          <div className="skeleton-lines">
            <Skeleton>
              <SkeletonItem size={16} />
            </Skeleton>
            <Skeleton>
              <SkeletonItem size={12} />
            </Skeleton>
          </div>
        </div>
      ))}
    </div>
  );
}

export function PageSkeleton() {
  return (
    <div className="page-skeleton" aria-busy="true" aria-label="加载中">
      <Skeleton className="skeleton-block">
        <SkeletonItem size={28} />
      </Skeleton>
      <div className="kpi-grid">
        {Array.from({ length: 4 }).map((_, index) => (
          <div className="card kpi-card" key={index}>
            <Skeleton>
              <SkeletonItem size={14} />
            </Skeleton>
            <Skeleton>
              <SkeletonItem size={32} />
            </Skeleton>
            <Skeleton>
              <SkeletonItem size={12} />
            </Skeleton>
          </div>
        ))}
      </div>
      <div className="card">
        <ListSkeleton rows={4} />
      </div>
    </div>
  );
}
