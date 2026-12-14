const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:18080').replace(/\/$/, '');

export interface LoginResponse {
  accessToken: string;
  tokenType: string;
  expiresAt: string;
  user: { username: string; role: string };
}

export interface Ticket {
  id: number;
  title: string;
  device: string;
  status: string;
  createdAt: string;
}

export interface PagedResult<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}

/** 携带 HTTP 状态码的 API 错误，便于界面区分 401 / 403 / 409。 */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
    readonly detail?: string,
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

async function request<T>(path: string, init: RequestInit, token?: string): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set('Accept', 'application/json');
  if (init.body) {
    headers.set('Content-Type', 'application/json');
  }
  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  let response: Response;
  try {
    response = await fetch(`${API_BASE_URL}${path}`, { ...init, headers });
  } catch {
    throw new ApiError(
      0,
      '无法连接 API',
      `请确认 API 已在 ${API_BASE_URL} 启动，并且 Cors:AllowedOrigins 允许当前页面来源。`,
    );
  }

  const text = await response.text();
  let payload: unknown = null;
  if (text) {
    try {
      payload = JSON.parse(text);
    } catch {
      payload = null;
    }
  }

  if (!response.ok) {
    const problem = payload as
      | { title?: string; detail?: string; errors?: Record<string, string[]> }
      | null;

    const fieldErrors = problem?.errors
      ? Object.values(problem.errors).flat().join('；')
      : undefined;

    throw new ApiError(
      response.status,
      problem?.title ?? `请求失败（HTTP ${response.status}）`,
      problem?.detail ?? fieldErrors,
    );
  }

  return payload as T;
}

export const api = {
  baseUrl: API_BASE_URL,

  login(username: string, password: string): Promise<LoginResponse> {
    return request<LoginResponse>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ username, password }),
    });
  },

  listTickets(
    token: string,
    filter: { status?: string; keyword?: string; page?: number; pageSize?: number },
  ): Promise<PagedResult<Ticket>> {
    const params = new URLSearchParams({
      page: String(filter.page ?? 1),
      pageSize: String(filter.pageSize ?? 50),
    });
    if (filter.status) {
      params.set('status', filter.status);
    }
    if (filter.keyword?.trim()) {
      params.set('keyword', filter.keyword.trim());
    }

    return request<PagedResult<Ticket>>(`/api/tickets?${params.toString()}`, { method: 'GET' }, token);
  },

  createTicket(token: string, input: { title: string; device: string }): Promise<Ticket> {
    return request<Ticket>(
      '/api/tickets',
      { method: 'POST', body: JSON.stringify(input) },
      token,
    );
  },

  closeTicket(token: string, id: number): Promise<Ticket> {
    return request<Ticket>(`/api/tickets/${id}/close`, { method: 'POST' }, token);
  },
};
