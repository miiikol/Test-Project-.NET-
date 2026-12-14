import { useCallback, useEffect, useRef, useState } from 'react';
import {
  Badge,
  Button,
  Card,
  CardHeader,
  Field,
  FluentProvider,
  Input,
  MessageBar,
  MessageBarBody,
  MessageBarTitle,
  Spinner,
  Subtitle2,
  Table,
  TableBody,
  TableCell,
  TableHeader,
  TableHeaderCell,
  TableRow,
  Text,
  Title2,
  Title3,
  makeStyles,
  tokens,
  webLightTheme,
} from '@fluentui/react-components';
import {
  AddRegular,
  ArrowClockwiseRegular,
  DismissRegular,
  LockClosedRegular,
  PersonRegular,
  SearchRegular,
} from '@fluentui/react-icons';
import { ApiError, api, type LoginResponse, type Ticket } from './api';
import { getTeamsSsoToken, isRunningInTeams } from './teamsAuth';

const SESSION_KEY = 'maintenance.teams-tab.session';

type Session = Pick<LoginResponse, 'accessToken' | 'user'>;

const STATUS_LABELS: Record<string, string> = {
  Open: '待处理',
  InProgress: '处理中',
  Closed: '已关闭',
};

const STATUS_COLORS: Record<string, 'warning' | 'informative' | 'success'> = {
  Open: 'warning',
  InProgress: 'informative',
  Closed: 'success',
};

const DEMO_ACCOUNTS = [
  { username: 'employee', password: 'Employee#123', role: 'Employee', hint: '查询 / 创建' },
  { username: 'engineer', password: 'Engineer#123', role: 'Engineer', hint: '查询 / 更新' },
  { username: 'admin', password: 'Admin#123', role: 'Admin', hint: '关闭工单' },
];

function readSession(): Session | null {
  try {
    const raw = sessionStorage.getItem(SESSION_KEY);
    return raw ? (JSON.parse(raw) as Session) : null;
  } catch {
    return null;
  }
}

/** 从 Bot 卡片「打开工单」的 ?ticket=<id> 参数读取目标工单号。 */
function readFocusTicketId(): number | null {
  const raw = new URLSearchParams(window.location.search).get('ticket');
  const id = raw ? Number.parseInt(raw, 10) : Number.NaN;
  return Number.isInteger(id) && id > 0 ? id : null;
}

function describeError(error: unknown): { title: string; detail: string } {
  if (error instanceof ApiError) {
    const hint =
      error.status === 401
        ? '登录状态已失效，请重新登录。'
        : error.status === 403
          ? '当前角色没有该操作权限（关闭工单需要 Admin）。'
          : error.status === 409
            ? '工单已关闭，不能重复关闭。'
            : error.status === 0
              ? 'API 未启动或网络不可达，请检查后端与 CORS 配置。'
              : '';
    return {
      title: error.message,
      detail: [error.detail, hint].filter(Boolean).join(' '),
    };
  }
  return { title: '操作失败', detail: error instanceof Error ? error.message : '未知错误' };
}

export default function App() {
  const styles = useStyles();
  const [session, setSession] = useState<Session | null>(() => readSession());
  const [focusTicketId] = useState<number | null>(() => readFocusTicketId());

  const handleLogin = (next: Session) => {
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(next));
    setSession(next);
  };

  const handleLogout = () => {
    sessionStorage.removeItem(SESSION_KEY);
    setSession(null);
  };

  return (
    <FluentProvider theme={webLightTheme}>
      <div className={styles.page}>
        {session ? (
          <Workspace session={session} onLogout={handleLogout} focusTicketId={focusTicketId} />
        ) : (
          <LoginView onLogin={handleLogin} />
        )}
      </div>
    </FluentProvider>
  );
}

function LoginView({ onLogin }: { onLogin: (session: Session) => void }) {
  const styles = useStyles();
  const [username, setUsername] = useState('employee');
  const [password, setPassword] = useState('Employee#123');
  const [error, setError] = useState<{ title: string; detail: string } | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const submit = async (event: React.FormEvent) => {
    event.preventDefault();
    setError(null);
    setNotice(null);
    setSubmitting(true);
    try {
      const result = await api.login(username.trim(), password);
      onLogin({ accessToken: result.accessToken, user: result.user });
    } catch (caught) {
      setError(describeError(caught));
    } finally {
      setSubmitting(false);
    }
  };

  const ssoLogin = async () => {
    setError(null);
    setNotice(null);
    try {
      const token = await getTeamsSsoToken();
      // 无租户时后端尚未接入 Entra Token 校验，这里只证明 SSO 代码链路可执行。
      setNotice(`已从 Teams 获取 SSO Token（长度 ${token.length}）。后端 Entra 校验待租户接入。`);
    } catch (caught) {
      setError({
        title: 'Teams SSO 获取失败',
        detail: caught instanceof Error ? caught.message : '当前环境可能不在 Teams 宿主中。',
      });
    }
  };

  return (
    <div className={styles.loginLayout}>
      <Card className={styles.loginCard}>
        <CardHeader
          header={
            <div>
              <Title2>设备维修工单</Title2>
              <Text block className={styles.muted}>
                Microsoft Teams Tab · 本地浏览器演示
              </Text>
            </div>
          }
        />

        <form className={styles.form} onSubmit={submit}>
          <Field label="用户名" required>
            <Input
              value={username}
              onChange={(_, data) => setUsername(data.value)}
              contentBefore={<PersonRegular />}
              autoComplete="username"
            />
          </Field>

          <Field label="密码" required>
            <Input
              type="password"
              value={password}
              onChange={(_, data) => setPassword(data.value)}
              contentBefore={<LockClosedRegular />}
              autoComplete="current-password"
            />
          </Field>

          <Button type="submit" appearance="primary" disabled={submitting}>
            {submitting ? <Spinner size="tiny" /> : '登录'}
          </Button>
        </form>

        {error && (
          <MessageBar intent="error">
            <MessageBarBody>
              <MessageBarTitle>{error.title}</MessageBarTitle>
              {error.detail}
            </MessageBarBody>
          </MessageBar>
        )}

        {notice && (
          <MessageBar intent="info">
            <MessageBarBody>{notice}</MessageBarBody>
          </MessageBar>
        )}

        <div className={styles.demoBox}>
          <Text weight="semibold">演示账号（Development 种子数据）</Text>
          {DEMO_ACCOUNTS.map((account) => (
            <button
              key={account.username}
              type="button"
              className={styles.demoRow}
              onClick={() => {
                setUsername(account.username);
                setPassword(account.password);
              }}
            >
              <Text>{account.username}</Text>
              <Text className={styles.muted}>{account.role}</Text>
              <Text className={styles.muted}>{account.hint}</Text>
            </button>
          ))}
        </div>

        {isRunningInTeams() && (
          <Button appearance="secondary" onClick={ssoLogin}>
            使用 Teams SSO 获取 Token
          </Button>
        )}

        <Text size={200} className={styles.muted}>
          API：{api.baseUrl}
        </Text>
      </Card>
    </div>
  );
}

function Workspace({
  session,
  onLogout,
  focusTicketId,
}: {
  session: Session;
  onLogout: () => void;
  focusTicketId: number | null;
}) {
  const styles = useStyles();
  const [tickets, setTickets] = useState<Ticket[]>([]);
  const [total, setTotal] = useState(0);
  const [status, setStatus] = useState('');
  const [keywordInput, setKeywordInput] = useState('');
  const [keyword, setKeyword] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<{ title: string; detail: string } | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [title, setTitle] = useState('');
  const [device, setDevice] = useState('');
  const [creating, setCreating] = useState(false);
  const [closingId, setClosingId] = useState<number | null>(null);
  const [focusNotice, setFocusNotice] = useState<string | null>(null);
  const focusHandled = useRef(false);
  const requestId = useRef(0);

  const isAdmin = session.user.role === 'Admin';

  const loadTickets = useCallback(
    async (nextStatus: string, nextKeyword: string) => {
      const currentRequest = ++requestId.current;
      setLoading(true);
      setError(null);
      try {
        const result = await api.listTickets(session.accessToken, {
          status: nextStatus || undefined,
          keyword: nextKeyword || undefined,
          page: 1,
          pageSize: 50,
        });
        if (currentRequest === requestId.current) {
          setTickets(result.items);
          setTotal(result.total);
        }
      } catch (caught) {
        if (currentRequest === requestId.current) {
          setError(describeError(caught));
        }
      } finally {
        if (currentRequest === requestId.current) {
          setLoading(false);
        }
      }
    },
    [session.accessToken],
  );

  useEffect(() => {
    void loadTickets(status, keyword);
  }, [loadTickets, status, keyword]);

  // 从 Bot 卡片跳转过来时，定位并高亮目标工单（等第一页列表加载完成后再执行一次）。
  useEffect(() => {
    if (!focusTicketId || focusHandled.current || loading || tickets.length === 0) {
      return;
    }
    focusHandled.current = true;
    if (tickets.some((ticket) => ticket.id === focusTicketId)) {
      setFocusNotice(`来自 Bot 卡片：已定位到工单 #${focusTicketId}`);
      const row = document.getElementById(`ticket-row-${focusTicketId}`);
      row?.scrollIntoView({ behavior: 'smooth', block: 'center' });
    } else {
      setFocusNotice(`来自 Bot 卡片：当前列表未包含工单 #${focusTicketId}`);
    }
  }, [focusTicketId, tickets, loading]);

  const createTicket = async (event: React.FormEvent) => {
    event.preventDefault();
    setError(null);
    setNotice(null);
    setCreating(true);
    try {
      const ticket = await api.createTicket(session.accessToken, {
        title: title.trim(),
        device: device.trim(),
      });
      setTitle('');
      setDevice('');
      setNotice(`已创建工单 #${ticket.id}（${ticket.title}）`);
      await loadTickets(status, keyword);
    } catch (caught) {
      setError(describeError(caught));
    } finally {
      setCreating(false);
    }
  };

  const closeTicket = async (ticket: Ticket) => {
    if (!window.confirm(`确认关闭工单 #${ticket.id}「${ticket.title}」？`)) {
      return;
    }
    setError(null);
    setNotice(null);
    setClosingId(ticket.id);
    try {
      await api.closeTicket(session.accessToken, ticket.id);
      setNotice(`工单 #${ticket.id} 已关闭`);
      await loadTickets(status, keyword);
    } catch (caught) {
      setError(describeError(caught));
    } finally {
      setClosingId(null);
    }
  };

  return (
    <div className={styles.workspace}>
      <header className={styles.header}>
        <div>
          <Title3>我的工单</Title3>
          <Text block className={styles.muted}>
            {session.user.username} · {session.user.role}
          </Text>
        </div>
        <Button appearance="subtle" icon={<DismissRegular />} onClick={onLogout}>
          退出
        </Button>
      </header>

      {focusNotice && (
        <MessageBar intent="info">
          <MessageBarBody>{focusNotice}</MessageBarBody>
        </MessageBar>
      )}

      <section className={styles.toolbar}>
        <div className={styles.filters}>
          {[
            { value: '', label: '全部' },
            { value: 'Open', label: '待处理' },
            { value: 'InProgress', label: '处理中' },
            { value: 'Closed', label: '已关闭' },
          ].map((item) => (
            <Button
              key={item.value || 'all'}
              size="small"
              appearance={status === item.value ? 'primary' : 'secondary'}
              onClick={() => setStatus(item.value)}
            >
              {item.label}
            </Button>
          ))}
        </div>

        <div className={styles.search}>
          <Input
            value={keywordInput}
            placeholder="按标题 / 设备搜索"
            onChange={(_, data) => setKeywordInput(data.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter') {
                setKeyword(keywordInput);
              }
            }}
          />
          <Button icon={<SearchRegular />} onClick={() => setKeyword(keywordInput)}>
            搜索
          </Button>
          <Button
            icon={<ArrowClockwiseRegular />}
            onClick={() => void loadTickets(status, keyword)}
            disabled={loading}
          >
            刷新
          </Button>
        </div>
      </section>

      {error && (
        <MessageBar intent="error">
          <MessageBarBody>
            <MessageBarTitle>{error.title}</MessageBarTitle>
            {error.detail}
          </MessageBarBody>
        </MessageBar>
      )}

      {notice && (
        <MessageBar intent="success">
          <MessageBarBody>{notice}</MessageBarBody>
        </MessageBar>
      )}

      <form className={styles.createForm} onSubmit={createTicket}>
        <Field label="标题" required>
          <Input
            value={title}
            onChange={(_, data) => setTitle(data.value)}
            placeholder="例如：空压机异响"
          />
        </Field>
        <Field label="设备" required>
          <Input
            value={device}
            onChange={(_, data) => setDevice(data.value)}
            placeholder="例如：EQ-001"
          />
        </Field>
        <Button
          type="submit"
          appearance="primary"
          icon={<AddRegular />}
          disabled={creating || !title.trim() || !device.trim()}
        >
          创建工单
        </Button>
      </form>

      <div className={styles.tableWrap}>
        {loading && (
          <div className={styles.loading}>
            <Spinner size="small" label="加载工单中..." />
          </div>
        )}

        <Table aria-label="工单列表" size="small">
          <TableHeader>
            <TableRow>
              <TableHeaderCell>#</TableHeaderCell>
              <TableHeaderCell>标题</TableHeaderCell>
              <TableHeaderCell>设备</TableHeaderCell>
              <TableHeaderCell>状态</TableHeaderCell>
              <TableHeaderCell>创建时间</TableHeaderCell>
              {isAdmin && <TableHeaderCell>操作</TableHeaderCell>}
            </TableRow>
          </TableHeader>
          <TableBody>
            {tickets.map((ticket) => (
              <TableRow
                key={ticket.id}
                id={`ticket-row-${ticket.id}`}
                className={ticket.id === focusTicketId ? styles.focusedRow : undefined}
              >
                <TableCell>{ticket.id}</TableCell>
                <TableCell>{ticket.title}</TableCell>
                <TableCell>{ticket.device}</TableCell>
                <TableCell>
                  <Badge
                    appearance="filled"
                    color={STATUS_COLORS[ticket.status] ?? 'subtle'}
                    shape="rounded"
                  >
                    {STATUS_LABELS[ticket.status] ?? ticket.status}
                  </Badge>
                </TableCell>
                <TableCell>{new Date(ticket.createdAt).toLocaleString('zh-CN')}</TableCell>
                {isAdmin && (
                  <TableCell>
                    <Button
                      size="small"
                      appearance="secondary"
                      disabled={ticket.status === 'Closed' || closingId === ticket.id}
                      onClick={() => void closeTicket(ticket)}
                    >
                      {closingId === ticket.id ? '关闭中...' : '关闭'}
                    </Button>
                  </TableCell>
                )}
              </TableRow>
            ))}
            {!loading && tickets.length === 0 && (
              <TableRow>
                <TableCell colSpan={isAdmin ? 6 : 5}>
                  <Subtitle2 className={styles.muted}>没有符合条件的工单</Subtitle2>
                </TableCell>
              </TableRow>
            )}
          </TableBody>
        </Table>
      </div>

      <Text size={200} className={styles.muted}>
        共 {total} 条 · 当前显示 {tickets.length} 条 · 数据来自 {api.baseUrl}
      </Text>
    </div>
  );
}

const useStyles = makeStyles({
  page: {
    minHeight: '100%',
    padding: '32px 20px',
    display: 'flex',
    justifyContent: 'center',
  },
  loginLayout: {
    width: '100%',
    maxWidth: '460px',
    display: 'flex',
    alignItems: 'center',
  },
  loginCard: {
    width: '100%',
    padding: '24px',
    display: 'flex',
    flexDirection: 'column',
    gap: '16px',
    boxShadow: tokens.shadow16,
  },
  workspace: {
    width: '100%',
    maxWidth: '1080px',
    display: 'flex',
    flexDirection: 'column',
    gap: '16px',
  },
  header: {
    display: 'flex',
    justifyContent: 'space-between',
    alignItems: 'center',
  },
  form: {
    display: 'flex',
    flexDirection: 'column',
    gap: '12px',
  },
  demoBox: {
    display: 'flex',
    flexDirection: 'column',
    gap: '6px',
    padding: '12px',
    borderRadius: tokens.borderRadiusMedium,
    backgroundColor: tokens.colorNeutralBackground3,
  },
  demoRow: {
    display: 'grid',
    gridTemplateColumns: '1fr 1fr 1fr',
    gap: '8px',
    border: 'none',
    background: 'transparent',
    textAlign: 'left',
    padding: '4px 6px',
    borderRadius: tokens.borderRadiusSmall,
    cursor: 'pointer',
  },
  toolbar: {
    display: 'flex',
    flexWrap: 'wrap',
    gap: '12px',
    justifyContent: 'space-between',
    alignItems: 'center',
  },
  filters: {
    display: 'flex',
    gap: '8px',
    flexWrap: 'wrap',
  },
  search: {
    display: 'flex',
    gap: '8px',
    flexWrap: 'wrap',
  },
  createForm: {
    display: 'grid',
    gridTemplateColumns: '2fr 1fr auto',
    gap: '12px',
    alignItems: 'end',
    padding: '16px',
    borderRadius: tokens.borderRadiusLarge,
    backgroundColor: tokens.colorNeutralBackground1,
    boxShadow: tokens.shadow4,
  },
  tableWrap: {
    position: 'relative',
    backgroundColor: tokens.colorNeutralBackground1,
    borderRadius: tokens.borderRadiusLarge,
    boxShadow: tokens.shadow4,
    overflow: 'auto',
  },
  loading: {
    position: 'absolute',
    inset: 0,
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: 'rgba(255,255,255,0.65)',
    zIndex: 1,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  focusedRow: {
    backgroundColor: tokens.colorBrandBackground2,
  },
});
