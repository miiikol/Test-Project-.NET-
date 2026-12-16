import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { chromium } from 'playwright-core';

// OpsDesk Web E2E（Playwright + 本机 Edge / Chromium）：
// 登录 → Dashboard → 工单筛选 → 关闭被 409 拦截 → 审批通过 → 关闭 → 重开 → 导出 CSV → 审批队列 → 角色范围 → 移动端 390px。
// 运行前需启动一个全新种子库的 OpsDesk.Api 并已构建前端（可用 scripts/run-web-e2e.ps1 一键执行）。

const BASE = (process.env.OPSDESK_WEB_URL || 'http://127.0.0.1:18092/app/').replace(/\/?$/, '/');
const SHOT_DIR = process.env.E2E_SCREENSHOT_DIR || '';
const HEADLESS = process.env.E2E_HEADLESS !== 'false';
const BROWSER_CHANNEL = process.env.E2E_BROWSER_CHANNEL || 'msedge';

const results = [];
const consoleErrors = [];
const pageErrors = [];

function log(message) {
  console.log(message);
}

function assert(condition, message) {
  if (!condition) {
    throw new Error(`ASSERT FAILED: ${message}`);
  }
  results.push(message);
  log(`PASS: ${message}`);
}

async function screenshot(page, name) {
  if (!SHOT_DIR) {
    return;
  }
  fs.mkdirSync(SHOT_DIR, { recursive: true });
  await page.screenshot({ path: path.join(SHOT_DIR, name), fullPage: true });
  log(`SHOT: ${name}`);
}

async function waitContains(page, selector, expected, timeout = 15000) {
  await page.waitForFunction(
    ({ sel, text }) => {
      const nodes = Array.from(document.querySelectorAll(sel));
      return nodes.some((node) => (node.textContent || '').replace(/\s+/g, ' ').includes(text));
    },
    { sel: selector, text: expected },
    { timeout },
  );
}

async function waitValueEquals(page, selector, expected, timeout = 15000) {
  await page.waitForFunction(
    ({ sel, value }) => {
      const node = document.querySelector(sel);
      return !!node && (node.textContent || '').trim() === value;
    },
    { sel: selector, value: expected },
    { timeout },
  );
}

async function waitGone(page, selector, timeout = 15000) {
  await page.waitForFunction((sel) => !document.querySelector(sel), selector, { timeout });
}

async function waitDialogClosed(page) {
  await page.waitForSelector('#dialog-confirm', { state: 'detached', timeout: 10000 });
  // Fluent Dialog 关闭有短暂退场动画，等页面稳定后再继续点击/截图。
  await page.waitForTimeout(250);
}

async function waitToastGone(page) {
  // 等 Fluent Toast 自动消失（DOM 移除）后再截图，避免 toast 遮住证据图或截到退场动画中间帧。
  await page.waitForSelector('[data-testid="app-toast"]', { state: 'detached', timeout: 15000 });
  await page.waitForTimeout(300);
}

async function main() {
  const browser = await chromium.launch({ channel: BROWSER_CHANNEL, headless: HEADLESS });
  const context = await browser.newContext({
    viewport: { width: 1440, height: 1000 },
    acceptDownloads: true,
    locale: 'zh-CN',
  });
  const page = await context.newPage();

  page.on('console', (msg) => {
    if (msg.type() === 'error') {
      const text = msg.text();
      // 预期的 409 / 401 响应会触发浏览器网络日志，单独记录但不视为页面错误。
      if (text.includes('409') || text.includes('Conflict')) {
        return;
      }
      consoleErrors.push(text);
    }
  });
  page.on('pageerror', (error) => pageErrors.push(String(error)));

  // 1. 登录页
  await page.goto(BASE, { waitUntil: 'domcontentloaded' });
  await page.waitForSelector('#login-username', { timeout: 20000 });
  assert((await page.title()).includes('OpsDesk'), '登录页标题包含 OpsDesk');
  assert((await page.locator('#login-page').count()) === 1, '登录页渲染');
  await screenshot(page, 'opsdesk-web-login.png');

  await page.fill('#login-username', 'admin');
  await page.fill('#login-password', 'Admin#123');
  await page.click('#login-submit');
  await page.waitForSelector('[data-testid="dashboard-page"]', { timeout: 20000 });

  // 2. Dashboard
  await waitValueEquals(page, '[data-testid="kpi-high"] .kpi-value', '3');
  await waitValueEquals(page, '[data-testid="kpi-visible"] .kpi-value', '8');
  await waitValueEquals(page, '[data-testid="kpi-closed"] .kpi-value', '3');
  await waitValueEquals(page, '[data-testid="kpi-approval"] .kpi-value', '3');
  await waitContains(page, '[data-testid="current-user"]', 'admin');
  await waitContains(page, '[data-testid="current-user"]', 'Admin');
  await page.waitForSelector('[data-testid="pending-item-1"]', { timeout: 15000 });
  assert(true, 'Dashboard：High 未闭环 3 / 待审批 3 / 可见 8 / 已关闭 3，当前用户为 admin');
  await screenshot(page, 'opsdesk-web-dashboard.png');

  // 3. 工单列表：筛选、空态与详情
  await page.click('[data-testid="nav-tickets"]');
  await page.waitForSelector('[data-testid="tickets-page"]', { timeout: 15000 });
  await waitContains(page, '[data-testid="tickets-summary"]', '筛选结果 8 / 可见 8 条');
  await page.selectOption('#filter-status', 'Closed');
  await waitContains(page, '[data-testid="tickets-summary"]', '筛选结果 3 / 可见 8 条');
  await page.selectOption('#filter-priority', 'High');
  await waitContains(page, '[data-testid="tickets-summary"]', '筛选结果 1 / 可见 8 条');
  assert(true, '工单列表：状态 + 优先级组合筛选（Closed + High → 1 条）');

  await page.selectOption('#filter-status', 'All');
  await page.selectOption('#filter-priority', 'All');
  await page.fill('#ticket-search', '不存在的关键字');
  await page.waitForSelector('[data-testid="tickets-empty"]', { timeout: 15000 });
  assert(true, '工单列表：无匹配时展示空态');
  await page.click('[data-testid="tickets-clear-filters"]');
  await waitContains(page, '[data-testid="tickets-summary"]', '筛选结果 8 / 可见 8 条');
  await page.fill('#ticket-search', '空压机');
  await waitContains(page, '[data-testid="tickets-summary"]', '筛选结果 1 / 可见 8 条');
  await page.click('[data-testid="ticket-row-1"]');
  await page.waitForSelector('[data-testid="ticket-detail-page"]', { timeout: 15000 });
  await waitContains(page, '[data-testid="ticket-title"]', '空压机异响');
  await waitContains(page, '[data-testid="action-hint"]', '待审批（Pending）');
  assert(true, '工单详情：#1 空压机异响，提示最新审批为 Pending');
  await screenshot(page, 'opsdesk-web-ticket-detail.png');

  // 4. 关闭被 409 拦截
  await page.click('#btn-close');
  await page.waitForSelector('#dialog-confirm', { timeout: 10000 });
  await page.click('#dialog-confirm');
  await page.waitForSelector('[data-testid="action-error"]', { timeout: 15000 });
  await waitDialogClosed(page);
  await waitContains(page, '[data-testid="action-error"]', 'approval_pending');
  await waitContains(page, '[data-testid="action-error"]', '409');
  await waitContains(page, '[data-testid="action-error"]', '审批未通过（Pending）');
  assert(true, '关闭 Pending High 工单被 409 approval_pending 拦截并展示可读错误');
  await screenshot(page, 'opsdesk-web-approval-409.png');

  // 5. 审批通过
  await page.click('#btn-approve');
  await page.waitForSelector('#dialog-comment', { timeout: 10000 });
  await page.fill('#dialog-comment', 'E2E 审批通过：现场风险可控');
  await page.click('#dialog-confirm');
  await waitDialogClosed(page);
  await waitContains(page, '[data-testid="approvals-list"]', '已通过');
  await waitContains(page, '[data-testid="action-hint"]', '最新审批已通过');
  await waitGone(page, '[data-testid="action-error"]');
  assert(true, '审批通过成功，提示可关闭工单');

  // 6. 关闭
  await page.click('#btn-close');
  await page.waitForSelector('#dialog-confirm', { timeout: 10000 });
  await page.click('#dialog-confirm');
  await waitDialogClosed(page);
  await waitContains(page, '.detail-badges', '已关闭');
  await waitContains(page, '[data-testid="action-hint"]', '工单已关闭');
  assert(true, '审批通过后关闭工单成功');
  await waitToastGone(page);
  await screenshot(page, 'opsdesk-web-ticket-closed.png');

  // 7. 重开（High 自动新建 Pending）
  await page.click('#btn-reopen');
  await page.waitForSelector('#dialog-confirm', { timeout: 10000 });
  await page.click('#dialog-confirm');
  await waitDialogClosed(page);
  await waitContains(page, '.detail-badges', '待处理');
  await waitContains(page, '[data-testid="approvals-list"]', '待审批');
  await waitContains(page, '[data-testid="action-hint"]', '待审批（Pending）');
  assert(true, '重开 High 工单成功，自动新建 Pending 重新审批');
  await waitToastGone(page);
  await screenshot(page, 'opsdesk-web-ticket-reopened.png');

  // 8. 导出 CSV
  await page.click('[data-testid="nav-reports"]');
  await page.waitForSelector('[data-testid="reports-page"]', { timeout: 15000 });
  await waitContains(page, '[data-testid="high-open-count"]', '3 条');
  await page.waitForSelector('[data-testid="high-open-item-1"]', { timeout: 15000 });
  await page.waitForSelector('[data-testid="high-open-item-5"]', { timeout: 15000 });
  await page.waitForSelector('[data-testid="high-open-item-7"]', { timeout: 15000 });
  assert(true, '导出与报表：High + 未闭环展示 #1/#5/#7 共 3 条');

  const [download] = await Promise.all([
    page.waitForEvent('download', { timeout: 20000 }),
    page.click('#btn-export-csv'),
  ]);
  const suggested = download.suggestedFilename();
  const downloadPath = await download.path();
  const bytes = fs.readFileSync(downloadPath);
  assert(bytes[0] === 0xef && bytes[1] === 0xbb && bytes[2] === 0xbf, 'CSV 导出文件带 UTF-8 BOM');
  const csvText = bytes.toString('utf8').replace(/^\uFEFF/, '');
  const lines = csvText.trim().split(/\r?\n/);
  assert(
    lines[0] === 'ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired',
    'CSV 导出表头为固定 10 列契约',
  );
  assert(lines.length - 1 === 8, `CSV 导出包含 8 行数据（实际 ${lines.length - 1}）`);
  assert(suggested.startsWith('opsdesk-tickets-') && suggested.endsWith('.csv'), `CSV 文件名符合契约：${suggested}`);
  await waitContains(page, '[data-testid="export-result"]', '已导出');
  assert(true, 'Admin 从报表页导出 CSV 成功（下载 + 内容校验）');
  await waitToastGone(page);
  await screenshot(page, 'opsdesk-web-reports.png');

  // 9. 审批队列：带意见通过 #5，自动刷新
  await page.click('[data-testid="nav-approvals"]');
  await page.waitForSelector('[data-testid="approvals-page"]', { timeout: 15000 });
  await page.waitForSelector('[data-testid="approval-card-1"]', { timeout: 15000 });
  await page.waitForSelector('[data-testid="approval-card-5"]', { timeout: 15000 });
  await page.waitForSelector('[data-testid="approval-card-7"]', { timeout: 15000 });
  assert(true, '审批队列展示 3 条 Pending 审批（#1/#5/#7）');
  await page.fill('#approval-comment-5', 'E2E 审批队列通过');
  await page.click('#approval-approve-5');
  await waitGone(page, '[data-testid="approval-card-5"]');
  await waitContains(page, '.list-summary', '2');
  assert(true, '审批队列带意见通过 #5 后自动刷新为 2 条');
  await waitToastGone(page);
  await screenshot(page, 'opsdesk-web-approvals.png');

  // 10. 移动端 390px 可用（同一 admin 会话，避免额外触发登录限流）
  await page.setViewportSize({ width: 390, height: 844 });
  await page.click('[data-testid="menu-button"]');
  await page.waitForSelector('.sidebar-open', { timeout: 10000 });
  await page.click('[data-testid="nav-dashboard"]');
  await page.waitForSelector('[data-testid="dashboard-page"]', { timeout: 15000 });
  await waitGone(page, '.sidebar-open');
  await page.waitForTimeout(300);
  await page.waitForFunction(() => document.documentElement.scrollWidth <= window.innerWidth + 1, null, {
    timeout: 10000,
  });
  assert(true, '移动端 390px：导航抽屉可打开，Dashboard 无横向溢出');
  await screenshot(page, 'opsdesk-web-mobile-dashboard.png');
  await page.click('[data-testid="menu-button"]');
  await page.waitForSelector('.sidebar-open', { timeout: 10000 });
  await page.click('[data-testid="nav-tickets"]');
  await page.waitForSelector('[data-testid="tickets-page"]', { timeout: 15000 });
  await waitGone(page, '.sidebar-open');
  await page.waitForTimeout(300);
  await page.waitForFunction(() => document.documentElement.scrollWidth <= window.innerWidth + 1, null, {
    timeout: 10000,
  });
  assert(true, '移动端 390px：工单列表卡片布局无横向溢出');
  await screenshot(page, 'opsdesk-web-mobile-tickets.png');
  await page.setViewportSize({ width: 1440, height: 1000 });

  // 11. 退出并切换 employee：角色范围与只读视角
  await page.click('[data-testid="nav-dashboard"]');
  await page.waitForSelector('[data-testid="dashboard-page"]', { timeout: 15000 });
  await page.click('[data-testid="logout-button"]');
  await page.waitForSelector('#login-username', { timeout: 15000 });
  await page.fill('#login-username', 'employee');
  await page.fill('#login-password', 'Employee#123');
  await page.click('#login-submit');
  await page.waitForSelector('[data-testid="dashboard-page"]', { timeout: 20000 });
  await waitValueEquals(page, '[data-testid="kpi-visible"] .kpi-value', '4');
  assert((await page.locator('[data-testid="nav-approvals"]').count()) === 0, 'Employee 导航不包含审批队列');
  assert(true, 'Employee 登录后可见工单 4 条（仅自己创建）');

  await page.click('[data-testid="nav-tickets"]');
  await page.waitForSelector('[data-testid="tickets-page"]', { timeout: 15000 });
  await page.click('[data-testid="ticket-row-1"]');
  await page.waitForSelector('[data-testid="ticket-detail-page"]', { timeout: 15000 });
  await waitContains(page, '[data-testid="action-hint"]', '只读视角');
  assert(await page.locator('#btn-close').isDisabled(), 'Employee 详情页关闭按钮禁用');
  assert(await page.locator('#btn-approve').isDisabled(), 'Employee 详情页审批按钮禁用');
  assert(await page.locator('#btn-reopen').isDisabled(), 'Employee 详情页重开按钮禁用');
  assert(true, 'Employee 详情页操作按钮禁用并展示角色原因');

  await page.click('[data-testid="nav-reports"]');
  await page.waitForSelector('[data-testid="reports-page"]', { timeout: 15000 });
  assert(await page.locator('#btn-export-csv').isDisabled(), 'Employee 导出按钮禁用');
  await waitContains(page, '[data-testid="export-hint"]', '仅 Admin 可导出 CSV');
  await page.goto(`${BASE}#/approvals`, { waitUntil: 'domcontentloaded' });
  await page.waitForSelector('[data-testid="approvals-page"]', { timeout: 15000 });
  await waitContains(page, '[data-testid="approvals-page"]', '审批队列仅 Admin 可用');
  assert(true, 'Employee 访问审批队列显示 Admin 专属提示');

  // 12. 会话清理：退出后刷新回登录页
  await page.click('[data-testid="logout-button"]');
  await page.waitForSelector('#login-username', { timeout: 15000 });

  assert(pageErrors.length === 0, `无未捕获页面异常（实际 ${pageErrors.length}）`);
  assert(consoleErrors.length === 0, `无异常 console error（实际 ${consoleErrors.length}）`);

  await browser.close();
  log(`WEB_E2E: PASS (${results.length} checks)`);
}

main().catch(async (error) => {
  console.error(`WEB_E2E: FAIL - ${error && error.stack ? error.stack : error}`);
  if (consoleErrors.length) {
    console.error('CONSOLE_ERRORS:', consoleErrors);
  }
  if (pageErrors.length) {
    console.error('PAGE_ERRORS:', pageErrors);
  }
  process.exit(1);
});
