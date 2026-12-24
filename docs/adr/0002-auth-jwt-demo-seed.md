# ADR-0002：认证与演示种子——JWT + PBKDF2，Production 默认不写入演示账号

- 状态：Accepted
- 日期：2026-12-17
- 决策人：项目作者
- 相关文档：[architecture.md](../architecture.md)、[opsdesk-ops.md](../opsdesk-ops.md)、[business-analysis.md](../business-analysis.md)、[opsdesk-web.md](../opsdesk-web.md)

## 背景（Context）

OpsDesk 早期用 `X-Demo-User` 请求头模拟身份；Week19 切到真实登录（见 ADR-0001）。后续需要同时满足两类场景：

- 本地演示/面试：一条命令启动，浏览器用 `admin / Admin#123` 等开发账号登录，PAD 脚本也能用同一登录接口取 token；
- 交付安全底线：直接部署到 Production 时，不能自动出现公开演示口令账号，也不能暴露 OpenAPI/Scalar。

同时仓库没有 Entra/M365 租户，不能依赖云端身份提供商。

## 决策（Decision）

1. **登录契约**：`POST /api/auth/login`，请求 `{ username, password }`，`username` 即 `mnt_User.mnt_EmployeeNo`（唯一列兼登录名，不新增 Username 列）；成功返回 `{ accessToken, tokenType: "Bearer", expiresAt, user }`。
2. **口令存储**：PBKDF2-HMACSHA256，随机 16 字节盐、10 万次迭代、32 字节密钥、固定时间比较；只存哈希，不返回给 DTO。
3. **令牌**：HS256 JWT，校验 issuer/audience/签名/有效期（默认 60 分钟、时钟偏移 30 秒）；签名密钥 ≥32 字符，仅由 User Secrets 或环境变量 `Jwt__SigningKey` 提供，不入库。
4. **端点保护**：除登录外所有 `/api/*` 必须带 `Authorization: Bearer <token>`；从 JWT claims 取 `MntUser.Id` 作为服务层 `actorId`；`X-Demo-User` 移除；`/health`、`/app/`（静态壳）、`/demo.html`、`/` 匿名。401 返回 `WWW-Authenticate: Bearer` + ProblemDetails `code=unauthorized`。
5. **登录限流**：按连接 IP 固定窗口默认 5 次/分钟（`Auth:LoginRateLimit:PermitLimit` 可配置，`<=0` 回退 5；本地演示脚本显式设 100 以支持 8 个演示账号快速切换），超限 429 ProblemDetails `code=rate_limited` + `Retry-After`；不做永久锁定，避免账号枚举。
6. **演示种子开关**：`Seed:DemoUsers`（环境变量 `Seed__DemoUsers`），未配置时取 `Environment.IsDevelopment()`；Development 默认写入 8 个多角色/多部门演示账号（2 Admin / 3 Engineer / 3 Employee）与 8 条基础种子工单，**Production 默认不写入**，仅显式 `true` 才写入（幂等）；`Seed:DemoProfile=rich` 时再幂等追加 `#9–#24` 共 24 条跨部门工单（Week24 补充）。`OpenApi:Enabled`（`OpenApi__Enabled`）同理控制 `/openapi/v1.json` 与 `/scalar/v1`，Production 默认关闭。
7. **本地显式开启**：`scripts/run-local-demo.ps1`、`scripts/start-opsdesk.ps1`、`docker-compose.opsdesk.yml` 显式设置两项开关并注明“仅本地演示”；脚本退出恢复环境变量；启动日志打印开关状态（含 `Seed:DemoProfile` 与限流阈值）但不输出密钥/口令。
8. **前端会话**：新版前端与 `/demo.html` 均将 JWT 存 `sessionStorage`（新版 key `opsdesk_app_session`），刷新保持、关标签页清除；401 自动清会话并提示过期回登录页；退出清空。

## 备选方案与代价（Alternatives）

| 备选 | 内容 | 为什么不选 / 代价 |
| --- | --- | --- |
| A. 继续 `X-Demo-User` 演示头 | 请求头直接传角色 | 无真实认证边界，任何人都可伪造角色；面试与交付都无法自证安全 |
| B. Cookie + 服务端会话 | 登录后下发 HttpOnly Cookie，服务端存会话 | 需要会话存储/CSRF 防护/过期清理；当前单实例本地演示收益低；前后端同源但 PAD 脚本/导出脚本用 Bearer 更直接 |
| C. 接入 Entra ID / SSO | 用真实租户身份替换本地账号 | 无租户，无法验证；本地演示仍需可用账号，反而增加配置门槛 |
| D. 每次启动随机化演示口令 | 启动时生成强口令打印到日志 | 演示脚本、PAD、文档和截图都依赖固定演示口令，可重复性变差 |
| E. 把演示种子写死在 appsettings | 任何环境都写 `admin/Admin#123` | 直接部署即带公开口令管理员，不可接受 |
| F. 刷新令牌 + 服务端吊销 | 短期 access + refresh，黑名单/版本号 | 当前交付与演示不需要在线吊销；增加存储与轮换复杂度；作为已知边界记录 |

## 后果（Consequences）

### 正面

- 认证边界真实可测：OpsDesk 108 个测试覆盖登录、JWT claims、错误口令 401、缺失/篡改/过期 token 401、角色 403、登录限流 429（含可配置限流）、Production 默认不种子/不暴露文档、8 个多角色演示账号与 rich 档范围。
- 演示可复现：`scripts/run-local-demo.ps1` 自动生成随机 JWT 密钥、显式开启本地演示开关；脚本与 PAD 对账直接用登录返回的 `accessToken`，无需手工填 token。
- 安全默认值清晰：Production 直接部署不会出现公开演示账号或接口文档；本地 compose/脚本的显式开启一目了然。
- 成本低：复用 v0 `JwtOptions`/`JwtTokenService`/`Pbkdf2PasswordHasher` 思路，服务层规则无需重写。

### 成本与代价

- **无刷新令牌/吊销**：token 有效期默认 60 分钟，过期需重新登录；密钥轮换需重启并全员重新登录。
- **无生产管理员 Bootstrap**：Production 默认无任何用户；需部署方显式受控初始化（临时开关或后续 CLI），当前未提供正式流程。
- **限流为单实例内存**：按连接 IP 分区；反向代理后可能同 IP，多实例需分布式限流与可信代理头配置。
- **登录态在 `sessionStorage`**：本地演示可接受，生产需评估 XSS/CSRF 与 HttpOnly Cookie。
- **演示口令公开**：`Seed__DemoUsers=true` 仅限本地演示，禁止公网/生产开启。
- **OpenAPI/Scalar 无鉴权登录流**：即使本地开启也只用于调试，Scalar 需手动填 Bearer token；生产默认关闭。

### 后续行动

1. 拿到租户后：评估 Entra ID 登录与后端 JWT 校验（Option C / Tenant Sprint）。
2. 生产化：补 Bootstrap 管理员 CLI/首次初始化流程、可信代理头与分布式限流、刷新令牌/吊销、HttpOnly Cookie/CSRF 方案。
3. 保持边界：任何演示脚本/容器 compose 继续显式标注本地演示开关，不在 Production 默认开启。
