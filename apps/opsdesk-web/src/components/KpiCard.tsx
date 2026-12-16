import type { ReactNode } from 'react';

export function KpiCard({
  label,
  value,
  subtitle,
  icon,
  tone = 'brand',
  testId,
  onClick,
}: {
  label: string;
  value: number | string;
  subtitle?: string;
  icon: ReactNode;
  tone?: 'brand' | 'warning' | 'danger' | 'success' | 'neutral';
  testId?: string;
  onClick?: () => void;
}) {
  const content = (
    <>
      <div className="kpi-top">
        <span className="kpi-label">{label}</span>
        <span className={`kpi-icon kpi-icon-${tone}`} aria-hidden="true">
          {icon}
        </span>
      </div>
      <div className="kpi-value">{value}</div>
      {subtitle ? <div className="kpi-sub">{subtitle}</div> : null}
    </>
  );

  if (onClick) {
    return (
      <button type="button" className="card kpi-card kpi-card-button" onClick={onClick} data-testid={testId}>
        {content}
      </button>
    );
  }

  return (
    <div className="card kpi-card" data-testid={testId}>
      {content}
    </div>
  );
}
