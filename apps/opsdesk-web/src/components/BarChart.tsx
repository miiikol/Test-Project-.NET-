export interface BarItem {
  label: string;
  value: number;
  color: string;
}

/** 轻量 CSS 条形图：不引入重型图表库，移动端与可访问性都更可控。 */
export function BarChart({ title, items }: { title: string; items: BarItem[] }) {
  const total = items.reduce((sum, item) => sum + item.value, 0);
  const summary = items.map((item) => `${item.label} ${item.value}`).join('，');
  return (
    <div className="bar-chart" role="img" aria-label={`${title}：${summary}`}>
      {items.map((item) => {
        const percent = total > 0 ? Math.round((item.value / total) * 100) : 0;
        return (
          <div className="bar-row" key={item.label}>
            <span className="bar-label">{item.label}</span>
            <div className="bar-track">
              <div
                className="bar-fill"
                style={{ width: `${total > 0 ? (item.value / total) * 100 : 0}%`, background: item.color }}
              />
            </div>
            <span className="bar-value">
              {item.value}
              <span className="bar-percent">{total > 0 ? ` · ${percent}%` : ''}</span>
            </span>
          </div>
        );
      })}
    </div>
  );
}
