import { clearSession, readSession, type LoginUser } from './session';

export type UserRole = 'Employee' | 'Engineer' | 'Admin';
export type TicketStatus = 'Open' | 'InProgress' | 'Closed';
export type TicketPriority = 'High' | 'Medium' | 'Low';
export type ApprovalDecision = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled';
export type HistoryAction = 'Created' | 'Assigned' | 'StatusChanged' | 'Commented' | 'Closed';

export interface UserDto {
  id: string;
  employeeNo: string;
  name: string;
  email: string;
  role: UserRole;
  department: string;
}

export interface TicketDto {
  id: string;
  ticketNumber: number;
  title: string;
  device: string;
  department: string;
  status: TicketStatus;
  priority: TicketPriority;
  requester: UserDto;
  assignee: UserDto | null;
  createdAt: string;
  closedAt: string | null;
  approvalRequired: boolean;
  version: number;
}

export interface HistoryDto {
  id: string;
  action: HistoryAction;
  changedBy: UserDto | null;
  changedAt: string;
  note: string;
}

export interface ApprovalDto {
  id: string;
  ticketId: string;
  approver: UserDto;
  decision: ApprovalDecision;
  comment: string;
  createdAt: string;
  decidedAt: string | null;
}

export interface TicketDetailDto {
  ticket: TicketDto;
  history: HistoryDto[];
  approvals: ApprovalDto[];
}

export interface LoginResponse {
  accessToken: string;
  tokenType: string;
  expiresAt: string;
  user: LoginUser;
}

export interface ApiFailureInit {
  status: number;
  code?: string;
  title?: string;
  detail?: string;
  retryAfter?: number | null;
  payload?: unknown;
}

/** 后端 ProblemDetails（400/401/403/404/409/429）与网络错误的统一表示。 */
export class ApiError extends Error {
  readonly status: number;
  readonly code?: string;
  readonly title?: string;
  readonly detail?: string;
  readonly retryAfter?: number | null;
  readonly payload?: unknown;

  constructor(init: ApiFailureInit) {
    super(init.detail ?? init.title ?? `HTTP ${init.status}`);
    this.name = 'ApiError';
    this.status = init.status;
    this.code = init.code;
    this.title = init.title;
    this.detail = init.detail;
    this.retryAfter = init.retryAfter;
    this.payload = init.payload;
  }
}

interface RequestOptions {
  method?: string;
  body?: unknown;
  signal?: AbortSignal;
}

function parseRetryAfter(value: string | null): number | null {
  if (!value) {
    return null;
  }
  const seconds = Number(value);
  return Number.isFinite(seconds) ? seconds : null;
}

function extractProblem(payload: unknown): { code?: string; title?: string; detail?: string } {
  if (payload && typeof payload === 'object') {
    const p = payload as Record<string, unknown>;
    const extensions = (p.extensions && typeof p.extensions === 'object'
      ? (p.extensions as Record<string, unknown>)
      : undefined);
    return {
      code: typeof p.code === 'string' ? p.code : (typeof extensions?.code === 'string' ? extensions.code : undefined),
      title: typeof p.title === 'string' ? p.title : undefined,
      detail: typeof p.detail === 'string' ? p.detail : undefined,
    };
  }
  if (typeof payload === 'string' && payload.trim().length > 0) {
    return { detail: payload.trim() };
  }
  return {};
}

async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const session = readSession();
  const headers: Record<string, string> = {};
  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }
  if (session?.accessToken) {
    headers.Authorization = `Bearer ${session.accessToken}`;
  }

  let response: Response;
  try {
    response = await fetch(path, {
      method: options.method ?? 'GET',
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      signal: options.signal,
    });
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') {
      throw error;
    }
    throw new ApiError({ status: 0, code: 'network', detail: '无法连接到 OpsDesk API，请确认服务已启动。' });
  }

  const text = await response.text();
  let payload: unknown = null;
  if (text) {
    try {
      payload = JSON.parse(text);
    } catch {
      payload = text;
    }
  }

  if (!response.ok) {
    const problem = extractProblem(payload);
    if (response.status === 401 && path !== '/api/auth/login') {
      clearSession();
      window.dispatchEvent(new Event('opsdesk:unauthorized'));
    }
    throw new ApiError({
      status: response.status,
      code: problem.code,
      title: problem.title,
      detail: problem.detail,
      retryAfter: parseRetryAfter(response.headers.get('Retry-After')),
      payload,
    });
  }

  return payload as T;
}

export const api = {
  login(username: string, password: string): Promise<LoginResponse> {
    return request<LoginResponse>('/api/auth/login', {
      method: 'POST',
      body: { username, password },
    });
  },

  getTickets(signal?: AbortSignal): Promise<TicketDto[]> {
    return request<TicketDto[]>('/api/tickets', { signal });
  },

  getTicket(id: string, signal?: AbortSignal): Promise<TicketDetailDto> {
    return request<TicketDetailDto>(`/api/tickets/${id}`, { signal });
  },

  decideApproval(
    id: string,
    decision: 'Approved' | 'Rejected',
    comment: string,
    version: number,
  ): Promise<TicketDetailDto> {
    return request<TicketDetailDto>(`/api/tickets/${id}/approvals`, {
      method: 'POST',
      body: { decision, comment: comment.trim() || null, version },
    });
  },

  resubmitApproval(id: string): Promise<TicketDetailDto> {
    return request<TicketDetailDto>(`/api/tickets/${id}/approvals/resubmit`, { method: 'POST' });
  },

  changeStatus(id: string, status: TicketStatus, version: number): Promise<TicketDetailDto> {
    return request<TicketDetailDto>(`/api/tickets/${id}/status`, {
      method: 'POST',
      body: { status, version },
    });
  },

  async exportTicketsCsv(): Promise<{ fileName: string; size: number }> {
    const session = readSession();
    const headers: Record<string, string> = {};
    if (session?.accessToken) {
      headers.Authorization = `Bearer ${session.accessToken}`;
    }

    let response: Response;
    try {
      response = await fetch('/api/exports/tickets.csv', { headers });
    } catch {
      throw new ApiError({ status: 0, code: 'network', detail: '无法连接到 OpsDesk API，请确认服务已启动。' });
    }

    if (!response.ok) {
      const text = await response.text();
      let payload: unknown = null;
      if (text) {
        try {
          payload = JSON.parse(text);
        } catch {
          payload = text;
        }
      }
      const problem = extractProblem(payload);
      if (response.status === 401) {
        clearSession();
        window.dispatchEvent(new Event('opsdesk:unauthorized'));
      }
      throw new ApiError({
        status: response.status,
        code: problem.code,
        title: problem.title,
        detail: problem.detail,
        payload,
      });
    }

    const blob = await response.blob();
    const disposition = response.headers.get('Content-Disposition') ?? '';
    const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition);
    const fileName = match ? decodeURIComponent(match[1]) : 'opsdesk-tickets.csv';

    const url = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = fileName;
    anchor.style.display = 'none';
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
    window.setTimeout(() => URL.revokeObjectURL(url), 1000);

    return { fileName, size: blob.size };
  },
};
