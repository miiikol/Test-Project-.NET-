import { useEffect, useState, type ReactNode } from 'react';
import { Avatar, Button } from '@fluentui/react-components';
import {
  ArrowDownload20Regular,
  Board20Regular,
  ClipboardTask20Regular,
  Navigation20Regular,
  Open20Regular,
  SignOut20Regular,
  TicketDiagonal20Regular,
} from '@fluentui/react-icons';
import { useAuth } from '../auth';
import { roleLabel, ROLE_SCOPES } from '../format';
import { navigate, type Route } from '../router';

const PAGE_TITLES: Record<string, string> = {
  dashboard: '仪表盘',
  tickets: '工单列表',
  'ticket-detail': '工单详情',
  approvals: '审批队列',
  reports: '导出与报表',
  'not-found': '页面不存在',
};

interface NavItem {
  key: string;
  label: string;
  path: string;
  icon: ReactNode;
}

export function AppShell({
  route,
  children,
}: {
  route: Route;
  children: ReactNode;
}) {
  const { user, isAdmin, logout } = useAuth();
  const [navOpen, setNavOpen] = useState(false);

  useEffect(() => {
    setNavOpen(false);
  }, [route]);

  if (!user) {
    return null;
  }

  const navItems: NavItem[] = [
    { key: 'dashboard', label: '仪表盘', path: '/dashboard', icon: <Board20Regular /> },
    { key: 'tickets', label: '工单', path: '/tickets', icon: <TicketDiagonal20Regular /> },
  ];
  if (isAdmin) {
    navItems.push({ key: 'approvals', label: '审批队列', path: '/approvals', icon: <ClipboardTask20Regular /> });
  }
  navItems.push({ key: 'reports', label: '导出与报表', path: '/reports', icon: <ArrowDownload20Regular /> });

  const activeKey = route.name === 'ticket-detail' ? 'tickets' : route.name;

  function go(path: string) {
    navigate(path);
    setNavOpen(false);
  }

  function handleLogout() {
    logout();
    navigate('/login');
  }

  return (
    <div className="app-shell" data-testid="app-shell">
      <aside className={`sidebar${navOpen ? ' sidebar-open' : ''}`} aria-label="主导航">
        <div className="sidebar-brand">
          <span className="brand-mark" aria-hidden="true">
            OD
          </span>
          <div>
            <div className="sidebar-brand-name">OpsDesk</div>
            <div className="sidebar-brand-sub">设备维保工单平台</div>
          </div>
        </div>

        <nav className="sidebar-nav">
          {navItems.map((item) => {
            const active = activeKey === item.key;
            return (
              <button
                key={item.key}
                type="button"
                className={`nav-item${active ? ' nav-item-active' : ''}`}
                onClick={() => go(item.path)}
                aria-current={active ? 'page' : undefined}
                data-testid={`nav-${item.key}`}
              >
                <span className="nav-icon" aria-hidden="true">
                  {item.icon}
                </span>
                <span>{item.label}</span>
              </button>
            );
          })}
        </nav>

        <div className="sidebar-footer">
          <div className="sidebar-scope">
            <div className="sidebar-scope-title">当前角色范围</div>
            <div>{ROLE_SCOPES[user.role] ?? user.role}</div>
          </div>
          <a className="sidebar-link" href="/demo.html">
            <Open20Regular aria-hidden="true" />
            <span>旧版工作台（保底）</span>
          </a>
          <div className="sidebar-version">OpsDesk · 本地演示</div>
        </div>
      </aside>

      {navOpen ? (
        <div
          className="sidebar-backdrop"
          role="presentation"
          onClick={() => setNavOpen(false)}
        />
      ) : null}

      <div className="main-area">
        <header className="topbar">
          <button
            type="button"
            className="menu-button"
            aria-label="打开导航菜单"
            onClick={() => setNavOpen((open) => !open)}
            data-testid="menu-button"
          >
            <Navigation20Regular />
          </button>
          <div className="topbar-title">{PAGE_TITLES[route.name] ?? 'OpsDesk'}</div>
          <div className="topbar-user">
            <Avatar name={user.name} size={32} color="colorful" aria-label={user.name} />
            <div className="topbar-user-meta" data-testid="current-user">
              <div className="topbar-user-name">
                {user.name}
                <span className="role-pill">{roleLabel(user.role)}</span>
              </div>
              <div className="topbar-user-sub">
                {user.employeeNo} · {user.role} · {user.department}
              </div>
            </div>
            <Button
              appearance="subtle"
              icon={<SignOut20Regular />}
              onClick={handleLogout}
              aria-label="退出登录"
              data-testid="logout-button"
            >
              <span className="logout-text">退出</span>
            </Button>
          </div>
        </header>

        <main className="page-content">{children}</main>
      </div>
    </div>
  );
}
