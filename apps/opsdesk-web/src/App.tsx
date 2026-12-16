import { useEffect, type ReactNode } from 'react';
import { Button, FluentProvider, Toaster, webLightTheme } from '@fluentui/react-components';
import { AuthProvider, useAuth } from './auth';
import { AppShell } from './components/AppShell';
import { EmptyState } from './components/States';
import { ApprovalsPage } from './pages/ApprovalsPage';
import { DashboardPage } from './pages/DashboardPage';
import { LoginPage } from './pages/LoginPage';
import { ReportsPage } from './pages/ReportsPage';
import { TicketDetailPage } from './pages/TicketDetailPage';
import { TicketsPage } from './pages/TicketsPage';
import { navigate, useHashRoute } from './router';
import { TOASTER_ID } from './toast';

function AppRoutes() {
  const { session } = useAuth();
  const { route } = useHashRoute();

  useEffect(() => {
    if (session && route.name === 'login') {
      navigate('/dashboard');
    }
  }, [session, route.name]);

  if (!session) {
    return <LoginPage />;
  }

  let page: ReactNode;
  switch (route.name) {
    case 'login':
      page = null;
      break;
    case 'dashboard':
      page = <DashboardPage />;
      break;
    case 'tickets':
      page = <TicketsPage />;
      break;
    case 'ticket-detail':
      page = <TicketDetailPage id={route.id} />;
      break;
    case 'approvals':
      page = <ApprovalsPage />;
      break;
    case 'reports':
      page = <ReportsPage />;
      break;
    case 'not-found':
      page = (
        <div className="card" data-testid="not-found-page">
          <EmptyState
            title="页面不存在"
            description={`未找到路由：${route.path}`}
            action={
              <Button appearance="primary" onClick={() => navigate('/dashboard')}>
                返回仪表盘
              </Button>
            }
          />
        </div>
      );
      break;
  }

  return <AppShell route={route}>{page}</AppShell>;
}

export default function App() {
  return (
    <FluentProvider theme={webLightTheme} className="app-root">
      <Toaster toasterId={TOASTER_ID} position="top-end" />
      <AuthProvider>
        <AppRoutes />
      </AuthProvider>
    </FluentProvider>
  );
}
