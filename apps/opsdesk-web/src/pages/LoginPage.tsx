import { useState, type FormEvent } from 'react';
import {
  Button,
  Field,
  Input,
  MessageBar,
  MessageBarBody,
  MessageBarTitle,
  Spinner,
} from '@fluentui/react-components';
import {
  CheckmarkCircle20Regular,
  LockClosed20Regular,
  Person20Regular,
  ShieldCheckmark20Regular,
} from '@fluentui/react-icons';
import { useAuth } from '../auth';
import { describeError } from '../errors';
import { navigate, parseHash } from '../router';

const DEMO_ACCOUNTS = [
  { username: 'admin', password: 'Admin#123', role: 'Admin', label: '管理员', desc: 'Facility · 审批 / 关闭 / 导出' },
  { username: 'admin2', password: 'Admin2#123', role: 'Admin', label: '管理员', desc: 'Production · 全局审批 / 导出' },
  { username: 'engineer', password: 'Engineer#123', role: 'Engineer', label: '工程师', desc: 'Facility · 本部门未闭环' },
  { username: 'engineer2', password: 'Engineer2#123', role: 'Engineer', label: '工程师', desc: 'Production · 本部门未闭环' },
  { username: 'engineer3', password: 'Engineer3#123', role: 'Engineer', label: '工程师', desc: 'Logistics · 本部门未闭环' },
  { username: 'employee', password: 'Employee#123', role: 'Employee', label: '员工', desc: 'Production · 仅自己的工单' },
  { username: 'employee2', password: 'Employee2#123', role: 'Employee', label: '员工', desc: 'Logistics · 仅自己的工单' },
  { username: 'employee3', password: 'Employee3#123', role: 'Employee', label: '员工', desc: 'Facility · 仅自己的工单' },
];

export function LoginPage() {
  const { login, notice, clearNotice } = useAuth();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ReturnType<typeof describeError> | null>(null);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) {
      return;
    }
    clearNotice();
    const trimmed = username.trim();
    if (!trimmed || !password) {
      setError({ status: 400, code: 'validation', headline: '输入校验失败', detail: '请输入用户名和密码' });
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await login(trimmed, password);
      const current = parseHash(window.location.hash);
      if (current.name === 'login' || current.name === 'not-found') {
        navigate('/dashboard');
      }
    } catch (err) {
      setError(describeError(err, '登录失败，请稍后重试'));
    } finally {
      setBusy(false);
    }
  }

  function fillAccount(account: (typeof DEMO_ACCOUNTS)[number]) {
    setUsername(account.username);
    setPassword(account.password);
    setError(null);
    clearNotice();
  }

  return (
    <div className="login-page" id="login-page" data-testid="login-page">
      <div className="login-card">
        <section className="login-brand" aria-label="OpsDesk 简介">
          <div className="brand-row">
            <span className="brand-mark" aria-hidden="true">
              OD
            </span>
            <div>
              <div className="brand-name">OpsDesk</div>
              <div className="brand-tagline">设备维保工单闭环平台</div>
            </div>
          </div>
          <p className="login-lead">报修 → 分配 → 处理 → 高优先级审批 → 关闭 → 重开/复审 → 报表导出，一套可审计的工单闭环。</p>
          <ul className="login-features">
            <li>
              <CheckmarkCircle20Regular aria-hidden="true" />
              <span>JWT 登录与按角色的数据范围</span>
            </li>
            <li>
              <CheckmarkCircle20Regular aria-hidden="true" />
              <span>High 工单审批 ↔ 关闭联动，409 子错误码可读提示</span>
            </li>
            <li>
              <CheckmarkCircle20Regular aria-hidden="true" />
              <span>Admin 导出 CSV，与 Power Automate Desktop 报表流对接</span>
            </li>
          </ul>
          <div className="demo-accounts">
            <div className="demo-accounts-title">本地演示账号（多角色 · 多部门，点击填入）</div>
            {DEMO_ACCOUNTS.map((account) => (
              <button
                key={account.username}
                type="button"
                className="demo-account"
                onClick={() => fillAccount(account)}
                data-testid={`demo-account-${account.username}`}
              >
                <span className="demo-account-main">
                  <strong>{account.username}</strong>
                  <span className="demo-account-role">{account.label}</span>
                </span>
                <span className="demo-account-desc">{account.desc}</span>
              </button>
            ))}
            <div className="demo-accounts-note">
              Facility / Production / Logistics 三个部门。双击 <code>start-opsdesk-demo.cmd</code> 或运行 <code>run-local-demo.ps1 -RichDemo</code> 可直接体验 24 条跨部门工单的完整范围差异。
            </div>
          </div>
          <a className="login-legacy-link" href="/demo.html">
            旧版工作台（保底） →
          </a>
        </section>

        <section className="login-form-panel">
          <div className="login-form-head">
            <h1>登录 OpsDesk</h1>
            <p>使用 EmployeeNo 与密码登录工作台</p>
          </div>

          {notice ? (
            <MessageBar intent="warning" id="login-notice" data-testid="login-notice" className="login-message">
              <MessageBarBody>
                <MessageBarTitle>会话提示</MessageBarTitle>
                {notice}
              </MessageBarBody>
            </MessageBar>
          ) : null}

          {error ? (
            <MessageBar intent="error" id="login-error" data-testid="login-error" className="login-message">
              <MessageBarBody>
                <MessageBarTitle>
                  {error.status ? `HTTP ${error.status} · ` : ''}
                  {error.headline}
                  {error.code ? <span className="code-chip">{error.code}</span> : null}
                </MessageBarTitle>
                {error.detail}
              </MessageBarBody>
            </MessageBar>
          ) : null}

          <form className="login-form" onSubmit={handleSubmit} noValidate>
            <Field label="用户名（EmployeeNo）" required>
              <Input
                id="login-username"
                name="username"
                value={username}
                onChange={(_, data) => setUsername(data.value)}
                contentBefore={<Person20Regular />}
                placeholder="例如 admin"
                autoComplete="username"
                autoFocus
                disabled={busy}
              />
            </Field>
            <Field label="密码" required>
              <Input
                id="login-password"
                name="password"
                type="password"
                value={password}
                onChange={(_, data) => setPassword(data.value)}
                contentBefore={<LockClosed20Regular />}
                placeholder="请输入密码"
                autoComplete="current-password"
                disabled={busy}
              />
            </Field>
            <Button
              id="login-submit"
              type="submit"
              appearance="primary"
              size="large"
              disabled={busy}
              icon={busy ? <Spinner size="tiny" /> : <ShieldCheckmark20Regular />}
              className="login-submit"
            >
              {busy ? '登录中…' : '登录'}
            </Button>
          </form>

          <div className="login-footnote">
            本地演示环境：生产默认不写入演示账号（<code>Seed__DemoUsers=false</code>），请勿在公网开启演示种子。
          </div>
        </section>
      </div>
    </div>
  );
}
