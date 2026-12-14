# 阶段二演示视频脚本（5–8 分钟）

> 说明：仓库无法自动产出真实录屏文件，本脚本是**可直接照读的分镜与旁白**。
> 录制完成后把视频链接回填到本文与 `ACCEPTANCE_STAGE2.md`。
>
> **必须在视频开头与结尾口播并字幕标注**：
> - 本演示是**本地代码轨**，运行在普通浏览器，**不是真实 Microsoft Teams 宿主**；
> - Graph / SharePoint 部分为 **mock / NoOp 降级**，**未真实调用 Microsoft Graph**；
> - 真实租户相关能力统一「待租户」，不伪造调用结果。

## 1. 录制前自检（1 分钟）

```powershell
# 终端 1：API
dotnet run -c Release --project src/Maintenance.Api --launch-profile http
# 终端 2：Tab
cd teams-app/tab; npm run dev
# 终端 3：Bot
dotnet run -c Release --project tools/TicketBot --launch-profile http
# 终端 4：Playground
agentsplayground start -e http://localhost:3978/api/messages -p 56150
```

- [ ] `http://localhost:18080/health`、`http://localhost:3978/health` 均返回 ok
- [ ] `http://localhost:5173` 可打开登录页
- [ ] `http://127.0.0.1:56150` 可打开 Playground
- [ ] 演示账号：`employee / Employee#123`、`admin / Admin#123`
- [ ] 录制工具：Windows 11 截图工具录屏，或 OBS（1920×1080，含鼠标）

## 2. 分镜与旁白

| 时间 | 画面 | 操作 | 旁白要点 |
| --- | --- | --- | --- |
| 0:00–0:30 | 标题页 / README | — | 项目定位：设备维修工单 API + Teams/Bot；本演示为**本地代码轨，非真实 Teams/Graph** |
| 0:30–1:30 | Scalar（18080/scalar） | 调 `POST /api/auth/login` 拿 JWT；用 employee 调 `POST /api/tickets/{id}/close` | 三角色权限：关闭需 Admin，employee 返回 403；JWT + ProblemDetails |
| 1:30–2:30 | Tab 登录页 | 用 employee 登录，展示工单列表 | React + Fluent UI；数据来自真实本地 API 18080 |
| 2:30–3:00 | Tab 创建工单 | 填标题/设备 → 创建 → 列表出现新工单 | 创建后提示「已创建工单 #N」 |
| 3:00–3:30 | Tab 管理视图 | 退出 → admin 登录 → 关闭工单 → 再关闭一次 | 关闭成功；重复关闭 409 |
| 3:30–4:00 | Tab `?ticket=` | 地址栏访问 `http://localhost:5173/?ticket=1` | Bot 卡片跳转后自动高亮定位工单 #1 |
| 4:00–5:00 | Playground | 发 `hello`（echo）、`/help`、`/ticket 1`（卡片） | Echo / 命令解析 / Adaptive Card：工单号、标题、设备、状态 |
| 5:00–5:30 | Playground 卡片 | 点「打开工单」 | 打开的是 Tab（5173 带 `?ticket=1`），**不是 401 JSON** |
| 5:30–6:30 | 代码 / 配置 | 展示 `Graph:Enabled=false`、NoOp 降级日志、`docs/graph-integration.md` | Graph/SharePoint 为 mock/NoOp，**未真实调用**；有租户后按 Tenant Day 清单执行 |
| 6:30–7:30 | 终端 | `dotnet test`（API 70 / GraphDemo 12 / TicketBot 34） | 全部离线测试通过；CI 三 job 全绿；覆盖率门禁 ≥70% |
| 7:30–8:00 | 架构图 / 收尾 | 切到 `docs/stage2-architecture.md` | 端到端架构、Tenant Day 清单；再次声明「真实 Teams/Graph 待租户」 |

## 3. 录制小贴士

- 每段先静置 1 秒再操作，方便后期剪辑与截图。
- 涉及 401/403/409 的场景放慢，让状态码清晰可见。
- Playground 右侧日志可调宽，展示 `202 / 201` 往返。
- 片头片尾各加一张「非真实 Teams / Graph」字幕卡。

## 4. 视频链接

- 状态：**待录制**（需在本机图形界面完成录制）
- 链接：_（录制后回填）_
- 录制人 / 日期：_（回填）_
