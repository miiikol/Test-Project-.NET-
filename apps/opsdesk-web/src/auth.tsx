import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api } from './api';
import { clearSession, readSession, writeSession, type LoginUser, type StoredSession } from './session';

interface AuthContextValue {
  session: StoredSession | null;
  user: LoginUser | null;
  isAdmin: boolean;
  notice: string | null;
  clearNotice: () => void;
  login: (username: string, password: string) => Promise<void>;
  logout: () => void;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [session, setSession] = useState<StoredSession | null>(() => readSession());
  const [notice, setNotice] = useState<string | null>(() => {
    // 页面加载时如果 sessionStorage 里有会话但 readSession 判定已过期并清理，给出提示。
    try {
      const raw = sessionStorage.getItem('opsdesk_app_session');
      if (raw && !readSession()) {
        return '登录已过期，请重新登录';
      }
    } catch {
      /* ignore */
    }
    return null;
  });

  useEffect(() => {
    const onUnauthorized = () => {
      clearSession();
      setSession(null);
      setNotice('登录已过期，请重新登录');
    };
    window.addEventListener('opsdesk:unauthorized', onUnauthorized);
    return () => window.removeEventListener('opsdesk:unauthorized', onUnauthorized);
  }, []);

  const login = useCallback(async (username: string, password: string) => {
    const result = await api.login(username, password);
    const next: StoredSession = {
      accessToken: result.accessToken,
      expiresAt: result.expiresAt,
      user: result.user,
    };
    writeSession(next);
    setSession(next);
    setNotice(null);
  }, []);

  const logout = useCallback(() => {
    clearSession();
    setSession(null);
    setNotice(null);
  }, []);

  const clearNotice = useCallback(() => setNotice(null), []);

  const value = useMemo<AuthContextValue>(
    () => ({
      session,
      user: session?.user ?? null,
      isAdmin: session?.user?.role === 'Admin',
      notice,
      clearNotice,
      login,
      logout,
    }),
    [session, notice, clearNotice, login, logout],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error('useAuth 必须在 AuthProvider 内使用');
  }
  return context;
}
