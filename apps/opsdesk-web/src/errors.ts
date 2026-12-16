import { ApiError } from './api';

/** 错误码 → 中文可读标签（与后端 ProblemDetails extensions.code 对应）。 */
export const ERROR_CODE_LABELS: Record<string, string> = {
  validation: '输入校验失败',
  unauthorized: '登录已过期',
  invalid_credentials: '用户名或密码错误',
  rate_limited: '请求过于频繁',
  forbidden: '没有权限',
  notfound: '未找到资源',
  conflict: '状态冲突',
  approval_pending: '审批未通过（Pending）',
  approval_rejected: '审批已驳回（Rejected）',
  approval_missing: '缺少有效审批',
  concurrency_conflict: '并发冲突（数据已被更新）',
  ticket_number_conflict: '工单编号生成冲突',
  network: '无法连接服务',
};

export function codeLabel(code?: string): string {
  if (!code) {
    return '';
  }
  return ERROR_CODE_LABELS[code] ?? code;
}

export interface ErrorView {
  status: number;
  code?: string;
  headline: string;
  detail: string;
}

export function describeError(error: unknown, fallback = '操作失败，请稍后重试'): ErrorView {
  if (error instanceof ApiError) {
    const headline = error.code ? codeLabel(error.code) : `请求失败（HTTP ${error.status || '网络异常'}）`;
    let detail = error.detail ?? error.title ?? fallback;
    if (error.code === 'rate_limited') {
      const wait = error.retryAfter ? `（约 ${error.retryAfter} 秒后重试）` : '（每分钟最多 5 次，请稍后再试）';
      detail = `登录请求过于频繁${wait}`;
    }
    if (error.status === 0 && error.detail) {
      detail = error.detail;
    }
    return { status: error.status, code: error.code, headline, detail };
  }
  if (error instanceof Error && error.message) {
    return { status: 0, headline: '请求失败', detail: error.message };
  }
  return { status: 0, headline: '请求失败', detail: fallback };
}
