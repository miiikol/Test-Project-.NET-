/** 登录会话（JWT + 用户摘要），只存 sessionStorage：关闭标签页即失效，不写 localStorage。 */
export interface LoginUser {
  employeeNo: string;
  name: string;
  role: string;
  department: string;
}

export interface StoredSession {
  accessToken: string;
  expiresAt: string;
  user: LoginUser;
}

const SESSION_KEY = 'opsdesk_app_session';

export function readSession(): StoredSession | null {
  try {
    const raw = sessionStorage.getItem(SESSION_KEY);
    if (!raw) {
      return null;
    }
    const parsed = JSON.parse(raw) as StoredSession;
    if (!parsed?.accessToken || !parsed?.user?.employeeNo) {
      return null;
    }
    if (parsed.expiresAt && new Date(parsed.expiresAt).getTime() <= Date.now()) {
      clearSession();
      return null;
    }
    return parsed;
  } catch {
    return null;
  }
}

export function writeSession(session: StoredSession): void {
  sessionStorage.setItem(SESSION_KEY, JSON.stringify(session));
}

export function clearSession(): void {
  sessionStorage.removeItem(SESSION_KEY);
}
