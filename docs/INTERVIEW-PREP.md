# SmartTaskManagement 面试解析材料

> 适用对象：面试前的你本人 ｜ 项目：SmartTaskManagement（Smart Task Management API，简历项目 1）
> 事实核对时间：2026-12-25。依据：项目 `README.md`、`docs/PROGRESS.md`、`src/**` 源码、`docker-compose.yml`、`Dockerfile`、`Directory.Packages.props`，以及本会话中实际执行的构建、单元测试与端到端验证结果。
>
> **使用原则**：本项目是**基于 MIT 开源项目二次开发**的作品，不是从零原创。面试中应主动说明底座来源，再讲自己的改造；只讲自己真正做过、能解释的部分。项目材料无法确认的内容，本文统一标注「(待补充：…)」，请按真实情况填写后再背。

---

## 一、一页项目概览

### 1.1 背景

- 这是求职作品集中三个项目的**项目 1**，定位是**后端任务管理 API**。
- 起点是开源项目 [Smart_Task_Management_API](https://github.com/Emmanuel-Ejeagha/Smart_Task_Management_API)（MIT 许可）。底座原本已经具备：.NET 8、EF Core、PostgreSQL、Hangfire 提醒任务、Serilog/Seq 日志、基础 CRUD。
- 选定时存在三个明显缺口：
  1. **认证依赖 Auth0**：本地演示需要外部账号与网络，流程不可控，也不方便在面试中讲清认证细节；
  2. **业务只有基础 CRUD**：缺少能体现业务建模能力的规则（指派、状态流转、查询筛选）；
  3. **技术栈与工程基线偏旧**：.NET 8、AutoMapper 12.0.1 存在 3 个 High 漏洞、运行环境（Docker/WSL）本机缺失。

### 1.2 目标

1. 让项目**本地可运行、可演示**：不依赖 Auth0，Docker Compose 一键拉起 PostgreSQL、Seq、API。
2. 补齐**可讲的业务规则**：任务指派/解绑、6 状态状态机校验、按标签/负责人/状态等字段筛选与分页。
3. 完成**技术栈升级与依赖治理**：.NET 8 → .NET 10，NuGet 漏洞清零。
4. 用**分层测试 + 真实端到端验证**证明改动有效，而不是"代码写完就算完成"。
5. 用文档沉淀决策与进度，形成可复盘的面试素材。

### 1.3 技术栈（与仓库实际一致）

| 类别 | 技术 |
|---|---|
| 框架 | .NET 10（ASP.NET Core 10.0.16） |
| 数据库 | PostgreSQL 16（`postgres:16-alpine`） |
| ORM | Entity Framework Core 10.0.16 + Npgsql 10.0.4 |
| 认证 | 自建 JWT（HS256）+ JWT Bearer（`Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.16） |
| 密码存储 | PBKDF2-HMAC-SHA256（`Rfc2898DeriveBytes.Pbkdf2`，210,000 次迭代） |
| 应用架构 | Clean Architecture 四层 + CQRS（MediatR 12.2.0）+ 领域事件 |
| 校验 | FluentValidation 11.12.0 |
| 映射 | 显式投影 `EntityMappings`（已移除 AutoMapper） |
| 后台任务 | Hangfire 1.8.25 + Hangfire.PostgreSql 1.21.1 |
| 日志 | Serilog（Console / File / Seq），Seq 容器 `datalust/seq:latest` |
| API 文档 / 版本 | Swashbuckle 10.3.1（Swagger UI）、Asp.Versioning 10.2.1 |
| 限流 | ASP.NET Core 内置 Rate Limiter（按 IP 滑动窗口） |
| 健康检查 | `AspNetCore.HealthChecks.NpgSql` + 自定义 Hangfire 检查 |
| 测试 | xUnit 2.9.3、Moq 4.20.72、FluentAssertions 8.8.0、Testcontainers.PostgreSql 4.17.0、Respawn 7.0.0 |
| 容器化 | Docker 多阶段构建 + Docker Compose |

### 1.4 当前状态（2026-12-25）

| 维度 | 状态 |
|---|---|
| 构建 | `dotnet build SmartTaskManagement.sln --no-incremental`：**0 error、10 warning**（均为既有 XML 注释、可空性、过时 API 与 xUnit 分析器提示，不影响构建） |
| 单元测试 | **Domain 54/54 + Application 23/23 = 77 个通过** |
| 端到端 | **61/61 项 HTTP 断言通过**（真实 API 容器 + PostgreSQL） |
| 运行态 | 容器 `smarttaskmanagement-api`、`smarttaskmanagement-seq`、`smarttaskmanagement-db` 运行中；`/health` 200、Swagger 200 |
| 数据 | E2E 临时租户/用户/工单已清理；保留 1 个真实租户、1 个账号、3 条种子任务 |
| 依赖安全 | 8 个项目 NuGet 漏洞扫描无已知漏洞（12-23 升级完成时） |
| 版本管理 | 已推送到个人仓库 [yyr7s/smart-task-management-api](https://github.com/yyr7s/smart-task-management-api)（private，单条干净 root commit `7303b71`）；GitHub Actions CI 首次运行 **成功**（[run #51794695646](https://github.com/yyr7s/smart-task-management-api/actions/runs/51794695646)） |
| 后续路线 | ~~Scalar + 统一 ProblemDetails~~ ✅ → ~~补 Testcontainers 集成测试与 CI~~ ✅ → ~~推送 GitHub~~ ✅ → 项目 2/3 |

**本地访问**：Swagger `http://127.0.0.1:5000/swagger` ｜ Seq `http://127.0.0.1:8081` ｜ PostgreSQL `127.0.0.1:5432` ｜ Hangfire Dashboard `http://127.0.0.1:5000/hangfire`（仅 Admin）。

### 1.5 架构与一次请求的旅程

```text
API 层（Controllers / Middleware / Filters）
   │  依赖 Application 与 Infrastructure
   ▼
Application 层（MediatR Handler / Validator / DTO / 仓储接口 / Pipeline Behaviors）
   │  只依赖 Domain
   ▼
Domain 层（WorkItem 实体、值对象、枚举、领域服务、领域事件、领域异常）  ← 无外部依赖
   ▲
Infrastructure 层（EF Core DbContext / 仓储实现 / 迁移 / JWT / Hangfire / 邮件 / 审计）
```

一次写请求（以"改状态"为例）：

```text
HTTP PATCH /api/v1/WorkItems/{id}/state
  → ApiControllerBase（模型校验过滤器、审计过滤器）
  → TenantMiddleware（未认证直接 401；有认证但无 tenantId claim 返回 403）
  → MediatR Send(ChangeWorkItemStateCommand)
      ① AuthorizationBehavior：检查请求上的 [Authorize("User")]，未认证 401 / 无角色 403（Admin 视为 User 的超集）
      ② ValidationBehavior：FluentValidation 校验（NewState 必须是合法枚举、ActualHours 0–1000）
      ③ LoggingBehavior：记录请求日志
      ④ TransactionBehavior：请求带 [Transactional] 时开启事务，异常回滚
  → ChangeWorkItemStateCommandHandler
      取当前用户/租户 → 查工单 → 校验租户归属 → WorkItemDomainService.CanTransitionToState
      → 调用实体方法 Start/Complete/Archive/Reopen/Hold/Cancel（内部改状态、写审计字段、抛领域事件）
      → 仓储 UpdateAsync → UnitOfWork.SaveChangesAsync → DispatchDomainEventsAsync
  → 返回 Result → 控制器转 ApiResponse
```

> 面试可讲的点：Controller 很薄，只做参数绑定与结果转换；权限、校验、日志、事务都是**横切关注点**，通过 MediatR Pipeline Behavior 统一处理；真正的业务规则在 Domain 实体与领域服务里，保证"无论从哪个入口进来规则都一致"。

---

## 二、推进时间线与阶段总览

| 阶段 | 时间 | 主题 | 关键动作 | 产出 / 验证 |
|---|---|---|---|---|
| 0 | 12-23 早 | 范围与需求确定 | 为简历项目选开源底座，确定任务管理 API 为项目 1，盘点缺口 | `projects/README.md`、`projects/STRUCTURE.md` |
| 1 | 12-23 晚 | 环境补齐 | Docker Desktop + WSL 2 + 代理；PostgreSQL 16、Seq、Hangfire 库；Redis/RabbitMQ 冒烟（项目 3） | `hello-world` 通过；数据库 `SmartTaskManagement`、`Hangfire` 建好 |
| 2 | 12-23 晚 | 认证改造 | Auth0 → 自建 JWT；用户表/刷新令牌表；5 个认证端点；密码哈希；令牌轮换与重放检测 | 认证全流程 HTTP 实测通过；38 个测试通过 |
| 3 | 12-23 晚 | 实操验证与安全修复 | Swagger Bearer 方案；日志脱敏；账号整理 | 日志不再记录密码/token；Swagger 可正常调用 |
| 4 | 12-23 晚 | 技术栈升级 | .NET 8 → 10；包升级；移除 AutoMapper；修复传递依赖漏洞；Dockerfile 更新 | 0 error；漏洞清零；Swagger 200；38 个测试通过 |
| 5 | 12-25 午 | 领域建模 | 指派/解绑规则；状态机校验；领域事件与领域测试 | Domain 测试扩充到 54 个通过 |
| 6 | 12-25 午 | 持久化与迁移 | EF 配置核对；`AddWorkItemAssignment` 迁移；应用到本地库 | 无待处理模型改动；存量数据不受影响 |
| 7 | 12-25 午 | API 与状态机校验、查询筛选 | 新增指派/状态端点；创建支持指派；标签/负责人等筛选 | 端点 HTTP 实测通过；61 项 E2E 覆盖 |
| 8 | 12-25 午 | 测试与端到端验证 | Domain/Application 单测；真实容器 E2E；数据清理 | 77 单测 + 61 项 E2E 全通过 |
| 9 | 12-23 ~ 12-25 | 文档与工程化 | README / PROGRESS / 进度文档；`.gitignore`、`.dockerignore`、`.env` 处理 | 文档可复现、仓库卫生改善 |
| 10 | 贯穿，12-25 重建验证 | 容器化运行 | Compose 三服务；多阶段 Dockerfile；健康检查；重建 API | 容器运行、`/health` 200 |

整体节奏：**先打通环境 → 再解决"认证"这个最大改造点 → 升级技术栈 → 补核心业务与测试 → 写文档沉淀**。每一步以"实测通过"为完成标志。

---

## 三、各阶段详情

### 阶段 0 · 范围与需求确定（12-23 早）

#### 操作过程

- 为简历中的三个项目寻找可改造的开源底座，确定任务管理 API（MIT）为项目 1。
- 将三个项目的定位、改造清单、进度写入 `projects/README.md` 与 `projects/STRUCTURE.md`。
- 对照招聘 JD 与底座现状，明确四个改造方向：认证去外部依赖、技术栈升级、补业务规则、补测试与验证。

#### 为什么这样做

- 从零写一个"能讲出工程深度"的项目周期太长；在成熟底座上做**增量改造**，可以更快进入真实问题（依赖漏洞、数据库迁移、认证安全、容器化）。
- MIT 许可允许修改与再发布，但必须保留许可与署名，并在 README 说明"基于开源项目二次开发"。
- 先盘点缺口再动手，避免陷入"改了很多但讲不出重点"。

#### 面试可讲的点

- 选型标准：许可证是否友好、技术栈是否匹配岗位、是否有足够改造空间、能否本地闭环运行。
- 坦诚边界：哪些是原仓库已有的（分层骨架、Hangfire 提醒、Serilog、Swagger、Testcontainers 测试项目等），哪些是自己做的（自建 JWT、.NET 10 升级、指派/解绑、状态机校验与测试、筛选增强、日志脱敏、文档等）。
- 一句可背的话："这个项目不是我从零写的，是我基于一个 MIT 开源任务管理 API 做的工程化改造；改造的重点是认证自主可控、技术栈升级和可验证的业务规则。"

---

### 阶段 1 · 环境补齐与容器化底座（12-23 晚）

#### 操作过程

- 本机原本没有 Docker Desktop、WSL 2、PostgreSQL、Redis、RabbitMQ。
- 经本机代理下载并校验 **Docker Desktop 4.103.0**、**WSL 3.0.5.0**；启用 Windows 功能 `VirtualMachinePlatform` 与 `Microsoft-Windows-Subsystem-Linux` 后重启。
- 在 Docker Desktop 配置本机代理 `http://127.0.0.1:12450`，解决 Docker Hub 拉镜像超时。
- 用 `docker run --rm hello-world` 验证 Docker 可用。
- 启动项目依赖：`postgres:16-alpine`、`datalust/seq:latest`。首次启动 Seq 容器即退出——新版 Seq 首次运行必须设置登录密码或显式关闭认证，本地开发在 compose 中加 `SEQ_FIRSTRUN_NOAUTHENTICATION: "true"` 解决。
- 补建 Hangfire 使用的 `Hangfire` 数据库与 `postgres-init` 初始化脚本。
- 预拉 `redis:7`、`rabbitmq:3-management` 并各起临时容器冒烟（Redis `PONG`、RabbitMQ `Ping succeeded`）后清理——这一步是**为项目 3 准备环境**，不属于本项目运行时依赖。
- 备注：VS 2026 已没有独立的 "Container development" workload，所需 Docker 工具组件随 Azure 工作负载安装。

#### 为什么这样做

- 数据库、日志服务、消息队列都装在本机会污染系统且难复现；容器化后一条 `docker compose up` 即可得到一致环境，也贴近真实部署。
- 选 PostgreSQL 16：开源、与 Npgsql/EF Core 集成成熟，且后续标签筛选要用到 `jsonb`；选 Seq 是为了把 Serilog 结构化日志可视化，便于排查 EF 翻译、认证等问题。
- 本地开发关闭 Seq 登录认证只是为了降低本地门槛，属于**仅限本地**的取舍。

#### 面试可讲的点

- 环境搭建也是工程能力：Docker/WSL 安装、代理、Windows 功能启用、容器启动失败排查（看日志 → 查首次启动要求 → 改配置）。
- 会主动区分"本项目依赖"与"为其他项目预热的环境"。
- 生产环境不能照搬本地配置：Seq 必须开认证、密钥不能明文、需要 TLS。

---

### 阶段 2 · 认证改造：Auth0 → 自建 JWT（12-23 晚）

#### 操作过程

- 设计本地用户与刷新令牌存储：`ApplicationUser`、`RefreshToken` 实体与 EF 配置，生成项目第一个迁移 `InitialCreate`（建库建表）。
- 实现认证服务与端点：
  - `POST /api/v1/auth/register`：注册；**第一个注册用户成为 `Admin` 并加入默认租户**，后续注册用户为 `User` 并获得自己的 workspace（可传 `workspaceName`）。
  - `POST /api/v1/auth/login`：邮箱 + 密码换取 access token 与 refresh token。
  - `POST /api/v1/auth/refresh`：刷新令牌并轮换。
  - `POST /api/v1/auth/logout`：吊销传入的 refresh token。
  - `GET /api/v1/auth/me`：需 `Authorization: Bearer <accessToken>`，返回当前用户信息。
- 密码哈希：`Pbkdf2PasswordHasher` 使用 PBKDF2-HMAC-SHA256，**210,000 次迭代**、16 字节随机盐；存储格式为 `算法$迭代次数$盐$哈希`；校验时用 `CryptographicOperations.FixedTimeEquals` 做固定时间比较，并限制迭代次数在 10,000–1,000,000 之间。
- 访问令牌：`JwtTokenService` 使用 HS256 对称密钥签发，默认 **15 分钟**过期；Claims 包含 `NameIdentifier`（用户 ID）、`Email`、`Name`、`Role`、`tenantId`、`jti`。
- 刷新令牌：不透明随机串，**只存 SHA-256 哈希**（`TokenHash`），默认 **7 天**过期；每次刷新旧令牌标记 `Revoked` 并记录 `ReplacedByTokenHash`；若已吊销的令牌被重放，视为令牌泄露信号，**吊销该用户全部活跃 refresh token**；过期、登出也分别记录吊销原因（`Expired` / `LoggedOut`）。
- 签名密钥：本地用 user-secrets，Docker Compose 用 `.env` 的 `JWT_KEY`，不写进 appsettings；`.env` 从 Git 索引移除并加入 `.gitignore`，提供 `.env.example`。
- 顺手修复两个真实缺陷：
  1. `ApiControllerBase.Created<T>` 自递归调用导致栈溢出；
  2. `Admin` 无法通过 `[Authorize("User")]` 校验——JWT 只有一个角色声明，而首个用户是 Admin；改为"Admin 是 User 的超集"，并把无权限时的 500 修正为 403。
- 验证：注册、登录、刷新、重放、注销、角色与租户隔离全流程 HTTP 实测通过；38 个单元测试通过。

#### 为什么这样做

- **为什么不用 Auth0**：外部依赖意味着演示需要网络与第三方账号、令牌签发与刷新不可控、面试也讲不深。自建后本地闭环，且能完整讲清令牌生命周期。
- **为什么用 JWT 而不是 Session**：API 面向无状态调用，JWT 可携带用户、角色、租户信息，服务端无需保存会话；代价是 access token 在过期前无法主动失效，因此用**短过期时间（15 分钟）+ 可吊销的 refresh token 轮换**来平衡。
- **为什么用 HS256**：当前是单体服务，签发与验证方是同一服务，对称密钥更简单、性能更好；如果未来拆成多个资源服务或第三方要验签，应改为 RS256/ES256 + JWKS 公钥分发。
- **为什么 refresh token 只存哈希**：即使数据库被读，也无法直接拿 refresh token 去换新令牌；refresh token 是长期凭证，比密码更敏感。
- **为什么用 PBKDF2 而不是自己拼 SHA-256**：密码必须用慢哈希 + 随机盐；PBKDF2 是 .NET BCL 自带（`Rfc2898DeriveBytes.Pbkdf2`），不引入额外依赖；存储中记录算法与迭代次数，便于未来升级参数。代价是相比 Argon2id 抗 GPU 能力弱一些；如果允许引入依赖，可迁移到 Argon2id（待补充：是否计划迁移）。
- **为什么密钥不放配置文件**：避免误提交；本地 user-secrets、容器环境变量注入是常见做法。

#### 面试可讲的点

- 能完整口述：注册 → 登录拿双令牌 → 访问受保护接口带 Bearer → access 过期后用 refresh 换新 → 旧 refresh 被吊销 → 重放旧 refresh 触发全量吊销 → logout 吊销。
- 刷新令牌重放检测是亮点：不是"过期就完了"，而是主动识别被吊销令牌的再次使用并吊销该用户全部活跃令牌。
- 首个用户为 Admin 是业务规则，且与授权行为里的"Admin 是 User 超集"配套；这是一个实际踩过的坑。
- 讲清取舍：access token 无法即时吊销 → 用短 TTL；refresh 存哈希；HS256 适用于单体。

---

### 阶段 3 · 实操验证与安全修复（12-23 晚）

#### 操作过程

- 在 Swagger 里实际调用 `GET /api/v1/WorkItems` 返回 401：原因是请求没有带 `Authorization` 头；Swagger 原来的 securityScheme 是 ApiKey 方案，改为 `Http` + `bearer` 后，Authorize 弹窗只需粘贴裸 accessToken，Swagger 自动加 `Bearer ` 前缀。
- 发现日志泄露：`RequestResponseLoggingMiddleware` 原本只跳过 `/api/auth`，而真实路由是 `/api/v1/auth`，导致注册/登录的密码与 token 被写入日志。修复为：认证相关路径不记录请求体、响应体记为 `[redacted]`；敏感请求头（`Authorization`、`Cookie`、`Set-Cookie`、`X-Auth-Token`）掩码；其他 JSON 中的 password / token / secret 字段同样脱敏。随后重建 Seq 清空旧日志。
- 账号整理：删除占位账号，把真实账号（邮箱已脱敏）升为 Admin 并迁入默认租户（工作区名 `yyr7s 的工作区`），删除空工作区，吊销旧 refresh token。

#### 为什么这样做

- 只有真实点过 Swagger、真实发过请求，才能发现"代码看起来对但体验不对"的问题。
- 日志是安全审计面：密码和令牌一旦进日志，等于明文泄露；演示账号也要干净，避免面试官看到一堆脏数据。
- 改配置后要清旧日志，否则"已修复"但旧日志里仍能搜到密码。

#### 面试可讲的点

- 安全问题往往出在**路径前缀/配置与真实路由不一致**这种细节上；修复要覆盖请求体、响应体、请求头三类位置。
- 发现凭证曾进日志后，除了修复，还应建议用户更换曾暴露的密码。
- Swagger 的 `Http` + `bearer` 与 `ApiKey` 方案的区别。

---

### 阶段 4 · 技术栈升级：.NET 8 → .NET 10（12-23 晚）

#### 操作过程

- 8 个 csproj 的 `net8.0` 全部改为 `net10.0`。
- 在 `Directory.Packages.props` 集中升级包版本：EF Core / ASP.NET Core 10.0.16、Npgsql 10.0.4、Swashbuckle 10.3.1、Asp.Versioning 10.2.1、Serilog.AspNetCore 10.0.0、FluentValidation 11.12.0、xUnit 2.9.3 等。
- **移除 AutoMapper**：AutoMapper 12.0.1 存在 3 个 High 漏洞，修复版本改为商业许可。新增显式投影 `EntityMappings`（`WorkItem`/`Reminder`/`Tenant` → DTO），改掉 6 个查询 Handler 与相关测试。
- 漏洞治理：升级 Respawn 7.0.0 去掉旧的 Azure.Identity 传递依赖；直接引用 `Microsoft.Bcl.Cryptography 10.0.16` 覆盖漏洞版本。最终 `dotnet list package --vulnerable --include-transitive` 显示全部无漏洞。
- 适配新版本破坏性变更：
  - Swashbuckle 10 适配 `Microsoft.OpenApi` 2.x；
  - Asp.Versioning 10 需要补 `.AddMvc()`；
  - 本地与容器 API 的 Swagger 均返回 200。
- `Dockerfile` 改为 `mcr.microsoft.com/dotnet/sdk:10.0` 构建、`aspnet:10.0` 运行，并补 `COPY Directory.Packages.props`（否则集中包管理在镜像里 restore 失败）。
- 执行 `docker compose up -d --build api` 重建容器成功。
- 验证：干净重建 0 error；38 个测试通过；Admin / 临时 User 回归全通过。

#### 为什么这样做

- .NET 10 是当前长期支持版本（LTS），升级后技术栈更贴近招聘要求，也避免停留在旧版本。
- AutoMapper 的问题同时涉及安全与许可：移除后既清零漏洞，又避免商业许可风险；显式投影虽然多写代码，但映射行为透明、可调试、可单测。
- 传递依赖漏洞不能只看直接依赖：Respawn 的旧传递依赖通过升级消除，其余用显式引用覆盖到安全版本。

#### 面试可讲的点

- 升级步骤：改 TFM → 统一升级包 → 处理破坏性变更 → 重新构建 → 跑测试 → 重建容器做冒烟。
- 为什么移除 AutoMapper（漏洞 + 商业许可 + 透明度），代价是什么（手工维护映射、字段增加时需同步改）。
- `Directory.Packages.props` 集中版本管理的好处，以及 Dockerfile 需要复制该文件。
- 漏洞扫描要看传递依赖。

---

### 阶段 5 · 业务领域建模：指派/解绑与状态机（12-25 午）

#### 操作过程

- 在 `WorkItem` 实体中新增 `AssignedToUserId`（`private set`，可为空）与两个领域方法：
  - `AssignTo(Guid userId, string updatedBy)`：用户 ID 不能为空；`Archived`、`Completed`、`Cancelled` 状态拒绝指派；重复指派同一人直接 `return`（幂等 no-op）；否则写入负责人并更新审计字段。
  - `Unassign(string updatedBy)`：`Archived`、`Completed`、`Cancelled` 状态拒绝解绑；本来就未指派直接返回；否则清空负责人并更新审计字段。
  - 本轮补齐了 `Unassign` 对 `Completed` / `Cancelled` 的拒绝（原先只拦了 Archived），与 `AssignTo` 规则对齐，错误信息形如 `Cannot unassign a work item in Completed state`。
- 状态机集中在 `WorkItemDomainService.CanTransitionToState`：

| 当前状态 | 允许流转到 |
|---|---|
| Draft | InProgress、OnHold、Cancelled、Archived |
| InProgress | Completed、OnHold、Cancelled、Archived、Draft |
| Completed | Archived、Draft、InProgress |
| OnHold | InProgress、Cancelled、Archived |
| Cancelled | Draft、Archived |
| Archived | 终态，不允许任何流转 |

- 实体方法 `Start`、`Complete`、`Archive`、`Hold`、`Cancel`、`Reopen` 负责真正改状态、写审计字段、抛出 `WorkItemStateChangedDomainEvent`；其中：
  - `Complete` 设置 `CompletedAtUtc` 与 `ActualHours`，并取消所有待发送提醒；
  - `Archive`、`Cancel` 也会取消待发送提醒；
  - `Hold` 只允许从 Draft / InProgress 进入，已是 OnHold 则幂等返回；
  - `Cancel` 只允许从 Draft / InProgress / OnHold 进入，已是 Cancelled 幂等返回；
  - `Reopen` 回到 Draft 并清空 `CompletedAtUtc`，Archived 不可重开；
  - `MarkAsDeleted` 重写：Archived 状态禁止删除。
- 其他实体规则：创建时必须标题非空、租户非空，初始状态 `Draft`，抛出 `WorkItemCreatedDomainEvent`；`Update` 禁止修改 Archived；`AddTag` 对重复标签（忽略大小写）幂等；`IsOverdue()` 仅当有截止时间、已过期且状态不属于 Completed / Archived / Cancelled。
- 领域服务还提供 `CalculateProgressPercentage`（预估工时为 0 返回 0；Completed 返回 100；其余按实际/预估计算并封顶 100，InProgress 至少 1）与 `CanScheduleReminder`（Archived/Cancelled 不可排期；提醒必须在未来且不晚于截止时间；每个任务最多 5 个 Scheduled 提醒）。
- 新增领域测试：`WorkItemAssignmentAndStateTests` 覆盖指派、解绑、Hold、Cancel 的正常/幂等/异常路径，以及 `Unassign_Completed_ShouldThrow`、`Unassign_Cancelled_ShouldThrow`。

#### 为什么这样做

- 业务规则放在实体与领域服务里，而不是散落在 Controller：无论从创建接口还是指派接口进来，规则都一致。
- `AssignedToUserId` 用 `private set` + 领域方法修改，防止绕过规则直接赋值。
- 状态机用一张显式的白名单表表达，可读、可单测、便于面试时画出来；非法流转统一返回 `Cannot transition from X to Y`。
- 对"已经是目标状态"的操作做幂等 no-op，避免重复点击/重试造成无意义错误。
- 取消、归档、完成时联动取消待发送提醒，保证数据一致。

#### 面试可讲的点

- 富领域模型 vs 贫血模型：这里把"谁能被指派""哪些状态能流转""重复操作怎么处理"放在实体里，是能讲出取舍的设计。
- 为什么 Unassign 也要拒绝 Completed / Cancelled：已完成/已取消的任务不应再变更负责人，规则与 AssignTo 对齐。
- 幂等设计的具体体现（重复指派同一人、解绑未指派任务、重复 Hold/Cancel）。
- 领域事件：状态变更事件可用于后续审计/通知扩展；当前由 `UnitOfWork.DispatchDomainEventsAsync` 在保存后分发。

---

### 阶段 6 · 持久化与数据库迁移（12-25 午）

#### 操作过程

- 核对 `WorkItemConfiguration` 的 EF Core 映射：
  - 表名 `work_items`；主键 `ValueGeneratedNever()`；
  - `State`、`Priority` 枚举以**字符串**存储（`HasConversion`），可读性好、避免枚举值重排导致数据错位；
  - 时间字段统一 `timestamp with time zone`；
  - `Tags` 以 `jsonb` 存储：`HasConversion` 做 `List<string>` ↔ JSON 序列化，并用 `ValueComparer<List<string>>` 提供比较/哈希/快照，保证 EF 能正确追踪集合变更；
  - `RowVersion` 配置为 `IsRowVersion().IsConcurrencyToken()`；
  - 索引：`TenantId`、`State`、`Priority`、`DueDateUtc`、`CreatedAtUtc`；复合索引 `(TenantId, State)`、`(TenantId, DueDateUtc)`（带 `WHERE "DueDateUtc" IS NOT NULL` 过滤条件）、`(TenantId, AssignedToUserId)`；
  - 软删除：`DeletedAtUtc` + 全局查询过滤 `!w.DeletedAtUtc.HasValue`；
  - 关系：`WorkItem` → `Tenant` 外键 `Restrict`；`WorkItem` → `Reminder` 级联删除；`AssignedToUserId` **没有数据库外键**。
- 新增迁移 `20261225043940_AddWorkItemAssignment`（项目第二个迁移，前一个是 `InitialCreate`）：
  - `Up`：`work_items` 增加可空 `uuid` 列 `AssignedToUserId`；创建索引 `IX_work_items_TenantId_AssignedToUserId`；
  - `Down`：删索引、删列，可回滚。
- 检查 `has-pending-model-changes` 无改动；执行 `database update` 将迁移应用到本地库；原有用户与 3 条种子任务不受影响。

#### 为什么这样做

- 迁移让 schema 变更**版本化、可审计、可回滚**，比手工改表可靠；新增列选可空类型，存量行不需要回填默认值。
- 为什么 `AssignedToUserId` 不加外键：`ApplicationUser` 属于 Infrastructure 层，而领域聚合不拥有用户管理；同时业务要求"必须是同租户且活跃的用户"，这是应用层规则，数据库外键无法表达"活跃"与"同租户"，所以放在应用层用 `IUserRepository.IsActiveUserInTenantAsync` 校验。代价是数据库层没有强引用完整性，需要在应用层严格校验。
- 为什么标签用 `jsonb` 而不是独立标签表：标签数量少（创建时限制 ≤10 个、每个 ≤50 字符）、总是随任务一起读取、没有独立生命周期，内嵌 `jsonb` 避免多一次关联；代价是标签查询能力受限（见阶段 7 的 `@>` 取舍）。
- 为什么用字符串存枚举：可读、可演进；代价是数据库层不做枚举约束，依赖应用校验。

#### 面试可讲的点

- 能说出迁移内容、为什么 nullable、为什么加复合索引、`Down` 怎么写。
- `ValueComparer` 对 `jsonb` 集合追踪的必要性（没有它 EF 可能检测不到集合内部变化）。
- Npgsql 中 `RowVersion` 映射到 PostgreSQL 系统列 `xmin` 作为并发令牌（乐观并发）。12-25 晚更新：`GlobalExceptionHandler` 已把 `DbUpdateConcurrencyException` 映射为 409 `CONCURRENCY_CONFLICT`（不再表现为 500），并用测试故障控制器实测过；但仍没有自动重试，需要客户端刷新后重试。
- 全局软删除过滤器：查询自动排除已删除数据；但也要注意它会影响唯一性检查等场景。

---

### 阶段 7 · API 与状态机校验、查询筛选（12-25 午）

#### 操作过程

- **指派/解绑**：新增 `AssignWorkItemCommand` + Validator + Handler，以及 `PUT /api/v1/WorkItems/{id}/assignee`，请求体 `{ "assigneeUserId": "<guid>" }`，传 `null` 表示解绑。
  - Handler 取当前用户与租户；未认证/无租户返回失败；工单不存在返回失败；`workItem.TenantId != tenantId` 返回 `Access denied`；
  - 指派前调用 `IUserRepository.IsActiveUserInTenantAsync`，要求对方是同租户的**活跃用户**，否则 `Assignee must be an active user in the same tenant`；
  - 领域方法抛出的 `InvalidOperationException` 被捕获为业务失败结果；
  - Validator 校验 `Id` 非空、`AssigneeUserId` 若提供则不能是 `Guid.Empty`。
- **创建时可直接指派**：`CreateWorkItemCommand` 增加可选 `AssignedToUserId`；Handler 同样先校验活跃同租户用户，再创建任务并调用 `AssignTo`。创建还校验：标题必填且 ≤200、描述 ≤2000、预估工时 0–1000、截止时间不能早于当前时间 5 分钟以上、标签 ≤10 个且每个 ≤50 字符、同租户内标题唯一（忽略大小写）。
- **状态流转**：新增 `ChangeWorkItemStateCommand` + Validator + Handler，以及 `PATCH /api/v1/WorkItems/{id}/state`，请求体 `{ "newState": "InProgress" }`（字符串枚举）。
  - Validator：`NewState` 必须是合法枚举值，`ActualHours` 若提供则在 0–1000；
  - Handler：认证与租户校验 → 查工单 → 租户归属校验 → `CanTransitionToState` → `switch` 调用对应领域方法（`Start` / `Complete` / `Archive` / `Reopen` / `Hold` / `Cancel`）→ 仓储更新 → 保存并分发领域事件；
  - 非法流转返回失败信息 `Cannot transition from Draft to Completed` 这类明确文案。
- **列表查询增强**：`ListWorkItemsQuery` 接收分页、排序、筛选三个参数对象，交给 `WorkItemRepository.GetByTenantIdAsync`：
  - 默认按 `CreatedAtUtc` 倒序；排序字段白名单：`title`、`priority`、`dueDate`、`createdAt`、`state`，支持升/降序；未知字段回退默认排序；
  - 筛选字段白名单：

| `filtering.Field` | 行为 |
|---|---|
| `title` | 操作符 `Contains` / `StartsWith` / `Equals` |
| `state` | 枚举名，忽略大小写（Draft、InProgress、OnHold、Completed、Cancelled、Archived） |
| `priority` | 枚举名，忽略大小写（Low、Medium、High、Critical） |
| `dueDate` | 操作符 `GreaterThan` / `LessThan` / `Equals` |
| `tag` 或 `tags` | **精确、区分大小写**匹配：`urgent` 命中标签 `urgent`，不命中 `urgent-2` 或 `URGENT`；忽略操作符 |
| `assignedTo`（别名 `assignedToUserId`、`assignee`、`assigneeId`） | 用户 GUID 精确匹配，或 `unassigned` / `null` 查未指派；操作符 `Equals` / `Contains`；其他非 GUID 值返回空列表 |

  - 标签筛选实现：`EF.Functions.JsonContains(w.Tags, JsonSerializer.Serialize(new[] { tag }))`，由 Npgsql 翻译为 PostgreSQL 的 `jsonb @>` 包含运算；
  - 负责人筛选实现：`Guid.TryParse` 成功则 `AssignedToUserId == id`，否则 `Where(w => false)`；
  - 分页：先 `CountAsync` 总数，再排序、`Skip/Take`，返回 `PaginatedResult`；查询时 `Include(w => w.Reminders)`。
- **结果映射**：`ListWorkItemsQueryHandler` 用显式 `ToDto()` 映射，并补充 `IsOverdue` 与 `ProgressPercentage`（调用领域服务计算）。
- **错误语义**（实测口径）：
  - 未携带/无效 token → 401（TenantMiddleware / JWT 认证）；
  - 非管理员调用管理员接口 → 403（ForbiddenException）；
  - 校验失败（空标题、空 GUID 等）→ 400 `ValidationProblemDetails`；
  - Handler 返回的业务失败（工单不存在、跨租户 `Access denied`、非法流转、负责人不合规等）→ 400 `ApiResponse`，`success: false`，带 `message` 与 `errorCode`（`NOT_FOUND` / `UNAUTHORIZED` / `VALIDATION_ERROR` / `CONFLICT` / `GENERIC_ERROR`，由错误文本匹配得出）。

#### 为什么这样做

- CQRS + MediatR：命令与查询职责分离，Controller 只转发；权限、校验、日志、事务用 Pipeline Behavior 统一织入，新增用例时不用重复写。
- 租户隔离：列表按 `tenantId` 过滤；按 ID 操作时 Handler 显式比较 `workItem.TenantId` 与当前用户租户，防越权。
- 为什么不用 `w.Tags.Contains(tag)`、`ToLower()`、`ILike`：它们作用在 `jsonb` 数组元素上时 EF Core 无法翻译成 SQL，运行时报 500；改用 `EF.Functions.JsonContains` 可翻译为 `@>`，语义明确为"顶层元素整体包含"。
- 为什么标签是精确且区分大小写：`@>` 对 `jsonb` 字符串是精确比较；这是实现语义带来的取舍，已在 README 与 E2E 断言中写明，避免使用者误解。
- 字段与排序都走白名单 `switch`，不会把用户输入拼进 SQL；LINQ 参数化本身也防注入。
- 返回 `Result` 而不是直接抛异常：业务失败是预期路径，用返回值表达更清晰；异常留给真正的异常情况（由全局异常中间件转 ProblemDetails）。

#### 面试可讲的点

- 能画请求链路：Controller → MediatR → 四个 Behavior → Handler → Repository → UnitOfWork → EF Core → PostgreSQL。
- 多租户不是"给表加个 TenantId"这么简单：JWT 里带 `tenantId` claim → 中间件校验存在性 → 查询过滤 → 单条资源校验归属。
- 讲清 EF Core 的翻译边界：内存里能跑的 LINQ 不一定能翻译成 SQL；`jsonb` 数组上的字符串函数是典型坑；排查方法是看 500 日志里的 translation 异常，再查 Npgsql 提供的 DbFunctions。
- 能说明"业务失败返回 400 ApiResponse、校验失败返回 400 ValidationProblemDetails、异常返回 ProblemDetails"三套并存的现状，并主动说这是技术债、下一步统一。

---

### 阶段 8 · 测试与端到端验证（12-25 午）

#### 操作过程

- **Domain 单元测试**（xUnit + FluentAssertions，无数据库依赖）：
  - `WorkItemAssignmentAndStateTests`：20 个 `[Fact]` + 8 个 `[InlineData]` 用例（共 28 例），覆盖指派/解绑/Hold/Cancel 的成功、幂等、异常路径；
  - `WorkItemTest`：8 个 Fact + 3 个 InlineData（11 例），覆盖创建、更新、开始、完成、标签、提醒、逾期；
  - `WorkItemDomainServiceTests`：6 例，覆盖状态机、进度计算、提醒排期；
  - `EmailTests`：1 个 Fact + 8 个 InlineData（9 例）。
  - 合计 **54 例全部通过**。
- **Application 单元测试**（Moq 模拟仓储、当前用户、UnitOfWork）：
  - `AssignWorkItemCommandTests` 10 例：正常指派、解绑、负责人不合规、工单不存在、跨租户、已完成工单、未认证、Validator 边界；
  - `ChangeWorkItemStateCommandTests` 4 例：合法流转、工单不存在、Hold/Cancel 走领域方法并抛事件；
  - `CreateWorkItemCommandTests` 7 例：正常创建、标题重复、Validator 边界、带合法/非法负责人；
  - `WorkItemMappingTests` 2 例：DTO 映射与负责人字段。
  - 合计 **23 例全部通过**。
- **运行方式说明**：本会话中 `dotnet test SmartTaskManagement.sln` 报 testhost 访问被拒，改用 xUnit console runner 直接执行已构建的测试程序集（`xunit.console.dll ... -noshadow -parallel none`）；这是本机会话的进程权限限制，不是测试失败。普通终端/CI 应可直接 `dotnet test` → CI 上已实际运行并通过（[run #51794695646](https://github.com/yyr7s/smart-task-management-api/actions/runs/51794695646)）。
- **端到端 HTTP 验证**：Python 脚本 `.workbuddy-ai/tmp/e2e_assign.py` 对重建后的 API 容器与 PostgreSQL 发起真实请求，**61 项断言全部通过**。覆盖：
  - 注册临时租户；准备管理员、普通成员、非活跃成员、另一租户用户四类身份；
  - 创建带标签任务、指派、重复指派幂等、解绑、未指派解绑；
  - 状态流转到 Completed / OnHold / Cancelled / Archived，以及各状态下指派/解绑的拒绝；
  - 跨租户访问、未知工单、空 GUID、未认证 401；
  - 标签精确匹配与大小写（`urgent` 命中，`URGENT` / `urg` 不命中）、负责人筛选、未指派筛选、状态筛选、分页。
- **数据清理**：E2E 结束后按 `tenants.Name LIKE 'E2E %'` 删除 8 个临时租户、16 个用户、13 个工单、8 个 refresh token；保留真实租户 1 个、用户 1 个、3 条种子任务、1 条提醒、2 个 refresh token。
- **集成测试现状**（12-25 晚更新）：Infrastructure 19/19、API 37/37 全部通过（Testcontainers PostgreSQL + Respawn + WebApplicationFactory），合计 133 个测试；并在 GitHub Actions 托管 runner 上再次全部通过（见 5.6）。

#### 为什么这样做

- 测试金字塔：领域测试最快、最稳定，直接验证规则；应用层用 Mock 隔离数据库，验证 Handler 的编排、权限、租户校验；E2E 用真实容器验证 HTTP + JWT + 中间件 + EF Core + PostgreSQL 全链路。
- 不用 EF InMemory Provider 替代真实数据库：InMemory 不执行 SQL 翻译，`jsonb` 的 `@>` 问题只有真实 PostgreSQL 才能暴露。
- E2E 必须用真实 HTTP：401/403/400 的语义、中间件顺序、路由，只有发请求才能验证。

#### 面试可讲的点

- 能报出精确数字：Domain 54、Application 23、E2E 61；并能按测试类说明各自覆盖什么。
- 为什么 Application 测试要 Mock `IUserRepository` / `ICurrentUserService` / `IUnitOfWork`；为什么领域测试不 Mock。
- 诚实说明：当时的 E2E 是临时脚本，不在仓库测试项目里；随后已补 Testcontainers 集成测试（56 个）并接入 GitHub Actions，托管 runner 已跑通（见 5.6）。
- 一个真实细节：写 `Unassign_Completed_ShouldThrow` 时，最初测试准备代码直接对 Completed 任务调用 `AssignTo`，结果提前抛错导致测试失败；改为 `CreateDraft → AssignTo → Start → Complete → Unassign` 后才正确。说明测试本身也要遵守业务规则。

---

### 阶段 9 · 文档与工程化（12-23 ~ 12-25）

#### 操作过程

- 更新 `README.md`：技术栈改为 .NET 10 / EF Core 10 / 自建 JWT；新增认证端点说明、Work items 的指派/状态机/筛选说明、测试现状（77 单测 + 61 E2E）。
- 新建 `docs/PROGRESS.md`：按时间线记录推进节奏、各阶段动作、关键决策、踩坑与后续路线。
- 更新工作区进度文档：`projects/README.md`、`projects/STRUCTURE.md`、`.workbuddy-ai/setup/STATUS.md`、`.workbuddy-ai/memory/2026-12-25.md`。
- 仓库卫生：把旧提交中的 108 个 `bin/obj` 构建产物用 `git rm -r --cached` 移出索引，补充 `.gitignore` 与 `.dockerignore`；`.env` 从 Git 索引移除并加入 `.gitignore`，新增 `.env.example` 作为模板。
- NuGet 漏洞扫描清零（8 个项目）。
- 12-25 晚：以 orphan 方式重建为单条干净 root commit `7303b71`（不再携带上游历史与旧 `.env`），推送到个人私有仓库 https://github.com/yyr7s/smart-task-management-api ，保留 `upstream` 指向上游。

#### 为什么这样做

- 文档是面试复盘的载体：时间线、决策理由、踩坑与数据写下来，才能稳定讲述，不靠临场回忆。
- 构建产物进仓库会污染 diff、增大仓库与 Docker 构建上下文；`.env` 可能含密钥，绝不能留在版本库。
- 漏洞清零是安全基线，也是"能讲出依赖治理"的素材。

#### 面试可讲的点

- 工程化习惯：README 能让他人复现；进度文档记录决策；密钥有模板与注入方式。
- 会主动说"还没做的"：性能压测、并发实测、生产部署尚未做；已做的提交、CI、集成测试用真实链接与数字说话。

---

### 阶段 10 · 容器化运行（贯穿，12-25 重建验证）

#### 操作过程

- `docker-compose.yml` 定义三个服务：
  - `postgres`：`postgres:16-alpine`，端口 `5432:5432`，命名卷 `postgres_data`，挂载 `./postgres-init` 初始化脚本，健康检查 `pg_isready -U postgres`（5s 间隔、5s 超时、5 次重试）；
  - `seq`：`datalust/seq:latest`，端口 `5341:5341`、`8081:80`，本地开发 `SEQ_FIRSTRUN_NOAUTHENTICATION: "true"`；
  - `api`：`build: .`，`ASPNETCORE_ENVIRONMENT: Development`，`ASPNETCORE_URLS=http://+:5000`，端口 `5000:5000`、`5001:5001`，连接串通过环境变量注入（`ConnectionStrings__DefaultConnection`、`ConnectionStrings__HangfireConnection`），`Jwt__SigningKey: ${JWT_KEY}`，`Seq__ServerUrl: http://seq:5341`，`depends_on` 等待 postgres healthy、seq started，挂载 `aspnet_data_protection_keys` 卷。
- `Dockerfile` 多阶段：`sdk:10.0` 阶段复制 sln、`Directory.Packages.props`、各 csproj → `dotnet restore` → 复制源码 → `dotnet publish -c Release`；`aspnet:10.0` 运行阶段安装 curl（供健康检查）→ 复制发布产物 → `ENTRYPOINT ["dotnet", "SmartTaskManagement.API.dll"]`。
- 应用启动（Development 环境）自动执行 `Database.MigrateAsync()` 与 `SeedAsync()`，并注册 Hangfire 每分钟执行的到期提醒检查任务；失败时记录日志并继续启动。
- 12-25 用最新代码执行 `docker compose up -d --build api` 重建 API；`/health` 返回 200、Swagger 返回 200。
- 健康检查端点：`/health`（全部）、`/health/ready`（database、hangfire）、`/health/live`（存活）。
- 其他运行配置：API 版本默认 1.0，支持 URL 段 / `X-Api-Version` 头 / `api-version` 查询串；CORS 默认允许 `http://localhost:3000`、`http://localhost:4200`；限流按 IP 滑动窗口，默认 60 秒 100 次、队列 10、分 10 段，超限返回 429 与 `retryAfter`；Swagger 仅 Development 开放；Hangfire Dashboard 仅 Admin 可写、非 Admin 只读。

#### 为什么这样做

- Compose 让"数据库 + 日志 + API"一键启动，环境可销毁可重建；健康检查 + `depends_on: condition: service_healthy` 避免 API 比数据库先起来。
- 多阶段构建把 SDK 留在构建阶段，运行镜像只含运行时与发布产物，体积更小、攻击面更小；`curl` 是为健康检查/调试方便，生产镜像可再精简。
- 配置走环境变量：连接串、JWT 签名密钥不写死在镜像里；`.env` 只在本地使用且不入库。

#### 面试可讲的点

- 能讲多阶段构建、命名卷、healthcheck、depends_on 条件、端口映射。
- 能主动说生产化差距：TLS/HTTPS、密钥管理（Vault/K8s Secret）、Seq 开认证、容器非 root、镜像 tag 固定（`latest` 风险）、资源限制、数据库迁移在发布流程中的位置、分布式限流、备份与监控等 → (待补充：是否已有生产部署或压测数据)。

---

## 四、关键技术决策与踩坑清单

### 4.1 技术决策表（"为什么用这个而不是那个"）

| 决策 | 选了什么 | 为什么 | 代价 / 边界 |
|---|---|---|---|
| 开发底座 | 开源 MIT 项目二次开发 | 快速获得成熟分层与基础设施，专注增量改造 | 必须如实说明来源；要能讲清哪些是自己做的 |
| 架构 | Clean Architecture 四层 + CQRS（MediatR） | 依赖向内、领域可单测；横切关注点用 Pipeline Behavior 统一处理 | 文件与间接层变多，小项目有过度设计风险；换来的是可测试与可扩展 |
| 数据库 | PostgreSQL 16 | 开源、EF Core/Npgsql 成熟、支持 `jsonb`、部分索引、系统列 `xmin` 做乐观并发 | 需要了解 Npgsql 特有行为（如 jsonb 翻译） |
| ORM | EF Core 10 + 迁移 | 开发效率高、变更追踪、迁移版本化、LINQ 参数化防注入 | 复杂查询/批量性能不如 Dapper；需理解翻译边界；必要时可局部用 Dapper |
| 认证 | 自建 JWT（HS256）+ 短 access + 轮换 refresh | 去掉 Auth0 外部依赖，本地闭环，能讲清令牌生命周期 | 自担安全责任；access token 过期前无法吊销；单体用 HS256，多服务应改非对称 |
| 密码哈希 | PBKDF2-HMAC-SHA256，210,000 次，随机盐 | .NET BCL 内置、无需额外依赖；慢哈希抗暴力破解；存储算法与迭代次数便于升级 | 抗 GPU 弱于 Argon2id；未来可迁移 |
| 映射 | 移除 AutoMapper，改显式投影 `EntityMappings` | AutoMapper 12.0.1 有 3 个 High 漏洞，修复版商业许可；显式映射透明可测 | 手工维护成本；新增字段要同步改映射 |
| 标签存储 | `jsonb` 数组 + `ValueComparer` | 标签少、随任务读取、无独立生命周期，避免关联表 | 查询能力有限；精确区分大小写；无法做标签维度统计分析（需要时可拆表） |
| 标签筛选 | `EF.Functions.JsonContains` → `@>` | `ToLower`/`ILike`/`List.Contains` 在 jsonb 上无法翻译；`@>` 可翻译且语义明确 | 精确、区分大小写；部分匹配需求无法满足（需另设计，如 `jsonb_array_elements` 或拆表） |
| 并发控制 | `RowVersion` 乐观并发令牌（Npgsql 映射 `xmin`） | 不加长事务锁，提交时检测冲突 | `DbUpdateConcurrencyException` 已映射为 409 `CONCURRENCY_CONFLICT`（12-25 晚），仍无自动重试 |
| 删除策略 | 软删除 + 全局查询过滤；Archived 禁止删除 | 保留审计数据；业务状态保护 | 查询默认过滤已删数据；唯一性检查需注意过滤范围 |
| 限流 | ASP.NET Core 内置滑动窗口，按 IP，默认 100 次/60 秒、队列 10 | 框架内置、配置简单，防基础滥用 | 单机内存计数，多实例需分布式限流（Redis）；反向代理后需正确取客户端 IP |
| 后台任务 | Hangfire + PostgreSQL 存储 | 与现有数据库复用，Dashboard 可视化，适合提醒类任务 | 任务幂等与重试需业务保证；Dashboard 必须做权限控制（已限 Admin 可写） |
| 日志 | Serilog + Seq，敏感信息脱敏 | 结构化日志便于排查；Seq 可视化 | 本地 Seq 关闭认证仅限开发；日志保留与访问控制需生产配置 |
| API 文档 | Swashbuckle + Scalar（同源 OpenAPI） | 底座已有 Swagger UI；新增 `/scalar` 展示同一份 `swagger/v1/swagger.json` | 已做：Scalar 3.6.0 + 统一 ProblemDetails（RFC 9457） |
| 容器化 | Docker 多阶段 + Compose | 环境一致、一键启动、贴近部署 | 本地 Compose 非生产编排；生产化差距见阶段 10 |
| 测试 | xUnit + Moq + FluentAssertions + Testcontainers + Respawn；E2E 脚本 | 分层验证；133 个测试（77 单元 + 56 集成）；托管 runner 通过 | E2E 脚本未入库（集成测试已入库并接入 CI） |

### 4.2 踩坑清单（现象 → 根因 → 解决）

| # | 现象 | 根因 | 解决 | 可讲的点 |
|---|---|---|---|---|
| 1 | 新容器里 Seq 启动即退出 | 新版 Seq 首次运行必须设置密码或显式关闭认证 | compose 加 `SEQ_FIRSTRUN_NOAUTHENTICATION: "true"`（仅本地） | 看日志定位；区分开发与生产配置 |
| 2 | Docker Hub 拉镜像超时 | 直连网络不稳定 | Docker Desktop 配置本机代理 `127.0.0.1:12450`；重启/关闭代理后需恢复 | 环境排障链路 |
| 3 | Swagger 调接口返回 401 | securityScheme 是 ApiKey，请求未带正确 Bearer 头 | 改为 `Http` + `bearer`，粘贴裸 accessToken | OpenAPI 安全方案细节 |
| 4 | 注册/登录的密码与 token 出现在日志 | 日志中间件跳过 `/api/auth`，真实路由是 `/api/v1/auth` | auth 路径不记录请求/响应体；敏感头与 JSON 字段脱敏；重建 Seq 清旧日志 | 安全细节；修复后要清历史数据 |
| 5 | `Created<T>` 调用栈溢出 | 基类方法内部自递归 | 改为调用 `base.Created(...)` 并包装响应 | 读代码/实测能发现隐藏缺陷 |
| 6 | Admin 调业务接口被拒（500/403） | 请求类标注 `[Authorize("User")]`，Admin 角色不等于 User | 授权行为里让 Admin 成为 User 的超集；统一抛 Forbidden → 403 | 角色模型与授权规则要对齐 |
| 7 | 升级后依赖报漏洞 | AutoMapper 12.0.1 三个 High；Respawn 旧传递依赖 Azure.Identity | 移除 AutoMapper 改显式映射；升级 Respawn 7.0.0；显式引用 `Microsoft.Bcl.Cryptography 10.0.16` | 传递依赖漏洞治理与许可风险 |
| 8 | 升级到 .NET 10 后 Swagger/版本控制构建失败 | Swashbuckle 10 改用 Microsoft.OpenApi 2.x；Asp.Versioning 10 需 `.AddMvc()` | 适配 API；补 `.AddMvc()` | 大版本升级要读破坏性变更 |
| 9 | 容器内 restore 找不到集中包版本 | Dockerfile 没复制 `Directory.Packages.props` | 构建阶段补 `COPY Directory.Packages.props .` | 集中包管理在容器里的细节 |
| 10 | 标签筛选返回 500 | `List<string>.Contains` / `ToLower` / `ILike` 在 `jsonb` 上无法翻译成 SQL | 改用 `EF.Functions.JsonContains(w.Tags, json)` → `@>` | EF Core 翻译边界；看异常定位；查 Npgsql DbFunctions |
| 11 | Completed/Cancelled 任务还能被解绑 | `Unassign` 只拦了 Archived，与 `AssignTo` 不一致 | 补状态拒绝规则并加测试；E2E 断言更新 | 规则一致性；测试反推业务规则 |
| 12 | 写 `Unassign_Completed_ShouldThrow` 测试失败 | 测试准备阶段对 Completed 任务调用 `AssignTo`，提前抛错 | 改用 Draft → Assign → Start → Complete → Unassign 构造 | 测试本身也要遵守业务规则 |
| 13 | 本会话 `dotnet test` 报 testhost 访问被拒 | 会话进程权限限制，不是测试失败 | 改用 xUnit console runner 直接运行程序集 | 区分"环境问题"与"代码失败"；CI 待验证 |
| 14 | `jsonb` 集合更新可能不落库（代码注释中的既有修复） | EF 需要值比较器才能正确追踪集合内部变化 | 配置 `ValueComparer<List<string>>` | EF 变更追踪细节 |
| 15 | 已吊销 refresh token 被再次使用 | 可能是令牌被盗/重放 | 吊销该用户全部活跃 refresh token 并记日志告警 | 认证安全设计亮点 |

### 4.3 已知不足与技术债（面试主动坦白 + 改进方向）

| 项 | 现状 | 影响 | 改进方向 |
|---|---|---|---|
| 错误响应格式不统一 | 校验失败用 `ValidationProblemDetails`；Handler 业务失败用 `ApiResponse` 400；异常用 ProblemDetails；`errorCode` 靠错误文本包含关系推断 | 客户端处理不一致；"工单不存在"返回 400 而非 404 | 引入统一 ProblemDetails / ErrorOr，细化 404/409；下一步计划中的 Scalar + ProblemDetails |
| 并发冲突处理 | ✅ 已补：`DbUpdateConcurrencyException` → 409 `CONCURRENCY_CONFLICT`，集成测试 `DbUpdateConcurrencyException_Returns409` 覆盖 | 并发修改不再返回 500 | 已完成；仍无自动重试 |
| 多租户隔离 | 应用层过滤 + Handler 校验；无 PostgreSQL RLS | 新增查询若忘记带 `TenantId` 条件会越权 | 引入 RLS 或全局查询过滤器；代码评审清单 |
| 基于策略的授权 | `AuthorizationBehavior` 中 Policy 分支抛 `NotImplementedException` | 目前只用角色授权 | 需要时实现策略服务 |
| 集成测试 | ✅ 已补并运行：Infrastructure 19 + API 37 = 56 个，全部通过并纳入 CI | 真实 PostgreSQL 覆盖迁移、仓储、状态机、指派、jsonb 筛选、错误格式、Scalar | 已完成 |
| CI/CD | ✅ GitHub Actions 已配置并跑通（build + 单元 + 集成；未含 E2E 脚本） | 每次 push/PR 自动回归 | 已完成；后续可加 E2E |
| 性能数据 | 未做压测 | 无法回答 QPS/P99 类追问 | 用 k6/JMeter 对列表、创建、状态变更做基准测试 |
| E2E 脚本位置 | 位于 `.workbuddy-ai/tmp/e2e_assign.py`，不在仓库内 | 不可复用、不可评审 | 整理进 `scripts/` 或改成集成测试项目 |
| 版本管理 | ✅ 已推送个人仓库（单条干净 root commit `7303b71`，private） | 提交历史可讲；后续按阶段继续提交 | 可按阶段补充更细的提交历史 |
| 生产化 | 仅本地 Docker Compose | 无 TLS、密钥托管、监控告警、备份 | 生产部署清单逐项补齐 |
| 令牌与限流 | access token 过期前不可吊销；限流单机内存 | 多实例部署需分布式方案 | 令牌黑名单/版本号；Redis 分布式限流 |
| 依赖版本 | 部分镜像用 `latest`（Seq）；集成测试有 obsolete API 警告 | 可复现性与维护性 | 固定镜像 tag；清理过时 API 警告 |

---

## 五、当前质量基线（面试报数据用）

### 5.1 构建

| 项 | 命令 | 结果（2026-12-25 复测） |
|---|---|---|
| 全量重建 | `dotnet build SmartTaskManagement.sln --no-incremental` | **0 error、10 warning** |

10 个 warning 的构成（均为既有代码/测试项目的静态提示，不阻塞构建）：
- `CS1570` XML 注释格式错误 ×2（`IReminderRepository.cs`）；
- `CS8602` 可能解引用空引用 ×2（API 集成测试 `TenantsControllerTests.cs`、`WorkItemsControllerTests.cs`）；
- `CS0618` 过时 API ×4（Testcontainers `PostgreSqlBuilder()` 参数less 构造 ×2、`AuthenticationHandler` 的 `ISystemClock` 相关 ×2）；
- `xUnit1012` 测试参数使用 null ×2（`WorkItemTest.cs`、`EmailTests.cs`）。

### 5.2 单元测试（77 个全部通过）

| 测试程序集 | 测试类 | 用例数 | 主要覆盖 |
|---|---|---|---|
| Domain.UnitTests | `WorkItemAssignmentAndStateTests` | 28（20 Fact + 8 InlineData） | 指派/解绑/Hold/Cancel 的成功、幂等、拒绝路径与领域事件 |
| Domain.UnitTests | `WorkItemTest` | 11（8 Fact + 3 InlineData） | 创建、更新、开始、完成、标签、提醒、逾期 |
| Domain.UnitTests | `WorkItemDomainServiceTests` | 6 | 状态机、进度计算、提醒排期 |
| Domain.UnitTests | `EmailTests` | 9（1 Fact + 8 InlineData） | 邮箱值对象校验与相等性 |
| **Domain 小计** | | **54** | |
| Application.UnitTests | `AssignWorkItemCommandTests` | 10 | 指派/解绑编排、负责人校验、租户隔离、未认证、Validator |
| Application.UnitTests | `ChangeWorkItemStateCommandTests` | 4 | 合法流转、不存在、Hold/Cancel 走领域方法并抛事件 |
| Application.UnitTests | `CreateWorkItemCommandTests` | 7 | 创建、标题唯一、Validator、带负责人创建 |
| Application.UnitTests | `WorkItemMappingTests` | 2 | DTO 映射 |
| **Application 小计** | | **23** | |
| **合计** | | **77** | **Errors 0 / Failed 0 / Skipped 0** |

> 运行方式备注：本会话使用 xUnit console runner 执行构建产物（原因见踩坑 #13）；输出为 `Total: 54, Errors: 0, Failed: 0, Skipped: 0` 与 `Total: 23, Errors: 0, Failed: 0, Skipped: 0`。

### 5.3 端到端验证（61 项全部通过）

| 项 | 结果 |
|---|---|
| 脚本 | `.workbuddy-ai/tmp/e2e_assign.py`（Python，对运行中的 API 发真实 HTTP 请求） |
| 结果 | `SUMMARY: total=61 passed=61 failed=0` |
| 环境 | 重建后的 `smarttaskmanagement-api` 容器 + PostgreSQL 16 容器 |
| 身份覆盖 | 管理员、普通成员、非活跃成员、另一租户用户 |
| 场景覆盖 | 注册、登录、刷新、登出、重放检测；创建带标签任务；指派/重复指派/解绑/未指派解绑；流转到 Completed/OnHold/Cancelled/Archived 及各状态下指派/解绑拒绝；跨租户、未知工单、空 GUID、未认证 401；标签精确匹配与大小写、负责人/未指派/状态筛选、分页 |
| 清理 | 删除 8 个 E2E 临时租户、16 个用户、13 个工单、8 个 refresh token；保留 1 租户 / 1 用户 / 3 条种子任务 / 1 条提醒 / 2 个 refresh token |

### 5.4 运行时与依赖安全

| 项 | 结果 |
|---|---|
| 容器 | `smarttaskmanagement-api`、`smarttaskmanagement-seq`、`smarttaskmanagement-db`（healthy）运行中 |
| 健康检查 | `/health` 200；`/health/ready` 检查 database + hangfire |
| Swagger | `http://127.0.0.1:5000/swagger` 200 |
| 数据库 | PostgreSQL 16，数据库 `SmartTaskManagement`、`Hangfire` |
| 迁移 | 2 个：`InitialCreate`、`20261225043940_AddWorkItemAssignment`；`has-pending-model-changes` 无改动 |
| NuGet 漏洞 | 8 个项目扫描无已知漏洞（升级完成时） |

### 5.5 尚未验证 / 待补充

- (待补充：并发修改同一工单的实测结果)
- (待补充：性能压测数据，如创建/列表接口的 QPS、P50/P99)
- (待补充：生产环境部署情况——目前仅本地 Docker Compose)

### 5.6 12-25 晚更新：Scalar + ProblemDetails + Testcontainers + CI

| 项 | 结果 |
|---|---|
| API 文档 | `/scalar` 302 → `/scalar/` 200 HTML；`/swagger/v1/swagger.json` 200；Scalar 3.6.0 展示同一份 OpenAPI |
| 错误响应 | 全局统一 `application/problem+json`（RFC 9457）：业务异常、模型校验、401/403/404、未知路由、未处理异常、并发冲突；`DbUpdateConcurrencyException` 已映射为 409 `CONCURRENCY_CONFLICT` |
| 新增集成测试 | Infrastructure 19 + API 37 = 56（Testcontainers PostgreSQL 16、Respawn 清库、每个测试类独立容器并迁移到最新） |
| 本机测试 | 合计 **133/133 通过**（Domain 54 + Application 23 + Infrastructure 19 + API 37） |
| GitHub Actions | [run #51794695646](https://github.com/yyr7s/smart-task-management-api/actions/runs/51794695646) **success**（ubuntu-latest，13:47:21Z–13:49:01Z，约 1 分 40 秒；restore、Release build、单元测试、Testcontainers 集成测试全部绿色） |
| 仓库 | https://github.com/yyr7s/smart-task-management-api （private；`main` 分支，root commit `7303b71`） |
| 术语文档 | [`docs/TERMS.md`](TERMS.md)（Scalar / ProblemDetails / Testcontainers / CI 等） |

---

## 六、面试高频问答（可直接口述）

> 用法：每题先看"回答要点"的关键词，再用自己的话连成 30–60 秒的回答；数字与规则必须与第五节、附录一致。

### Q1. 用两分钟介绍一下这个项目。

**回答要点**：
- 背景与定位：求职作品集项目 1，基于 MIT 开源任务管理 API 二次开发，不是从零写。
- 起点问题：.NET 8、认证依赖 Auth0、只有基础 CRUD、AutoMapper 有漏洞。
- 我做了什么：自建 JWT 认证（PBKDF2、refresh 轮换与重放检测）；升级到 .NET 10 并清零 NuGet 漏洞；补任务指派/解绑与 6 状态状态机校验；增强标签/负责人筛选；Domain 54 + Application 23 单测、61 项 E2E 全通过；Docker Compose 可一键运行。
- 收获与不足：理解 EF Core 翻译边界、认证安全、迁移与测试分层；集成测试与 CI 还在补。

### Q2. 为什么选这个开源项目二次开发？哪些是你做的？

**回答要点**：
- 选型：MIT 许可、技术栈匹配后端岗位、有真实工程骨架（分层、Hangfire、Serilog、Swagger、测试项目）、改造成本可控。
- 诚实划界：原仓库提供分层骨架与基础设施；我做了认证替换、.NET 10 升级与依赖治理、指派/解绑、状态机校验与测试、筛选增强、日志脱敏、文档与容器验证。
- 体现能力：在他人代码上做增量改造、排障、回归，比"重写一个 demo"更接近真实工作。

### Q3. 为什么用 Clean Architecture 四层？会不会过度设计？

**回答要点**：
- 依赖向内：Domain 无外部依赖，可以纯单测；Application 只依赖 Domain；Infrastructure 实现接口；API 是入口。
- 收益：业务规则可脱离数据库测试；替换基础设施不动领域；横切逻辑集中在 Application/API。
- 坦白：对这个规模的项目，四层 + CQRS 确实增加了文件和间接层，有过度设计风险；但换来了清晰边界与可测试性，且是我为了讲清架构主动保留的。

### Q4. 为什么用 MediatR / CQRS？一次请求怎么走？

**回答要点**：
- Controller 只绑定参数、发送请求；每个用例一个 Command/Query + Handler。
- Pipeline 顺序：Authorization → Validation → Logging → Transaction。
- 好处：权限、校验、日志、事务只写一次；新增用例自动复用；Handler 可单测。
- 代价：调试链路变长、学习成本；不是所有项目都需要，适合用例多、横切逻辑多的场景。

### Q5. 为什么用 EF Core + PostgreSQL？为什么不用 Dapper 或 MySQL？

**回答要点**：
- EF Core：迁移版本化、变更追踪、LINQ 参数化、开发效率高；本项目以 CRUD 与规则为主，适配。
- PostgreSQL：开源、Npgsql 集成成熟、`jsonb` 支持标签、部分索引、`xmin` 做并发令牌。
- 对比 Dapper：复杂报表/批量场景 Dapper 更快更直接，但失去迁移与追踪；可以混用，当前不需要。
- 对比 MySQL/SQL Server：PostgreSQL 的 `jsonb` 与 `@>` 语义明确；SQL Server 有许可成本；MySQL 的 JSON 函数与 EF 翻译行为不同。这是基于本项目需求的取舍。

### Q6. 状态机是怎么实现的？为什么规则放两处（领域服务 + 实体）？

**回答要点**：
- `WorkItemDomainService.CanTransitionToState` 用白名单表回答"能不能从 X 到 Y"；实体方法 `Start/Complete/Hold/Cancel/Archive/Reopen` 负责"怎么变"：改状态、写审计字段、抛领域事件、联动取消提醒。
- Handler 先问领域服务是否允许，再调用实体方法；实体方法自身也做防御性校验（如 Archived 不可操作、Hold 仅限 Draft/InProgress）。
- 领域服务适合"跨状态的整体规则表"，实体方法适合"单个状态变更的行为与不变量"；规则集中、可单测、任何入口一致。
- 面试可画表（附录 B）。

### Q7. 并发下两个请求同时改同一个工单会怎样？

**回答要点**：
- `WorkItem.RowVersion` 配置为 `IsRowVersion().IsConcurrencyToken()`，Npgsql 映射到 PostgreSQL 系统列 `xmin`；保存时若版本变化会抛 `DbUpdateConcurrencyException`，属于乐观并发。
- 12-25 晚更新：`DbUpdateConcurrencyException` 已在 `GlobalExceptionHandler` 中映射为 409 `CONCURRENCY_CONFLICT`（有集成测试覆盖）；但没有自动重试，客户端需要提示刷新后重试，这是后续可改进点。
- 为什么选乐观并发：短事务、不加长锁；代价是冲突时要处理。

### Q8. 指派/解绑规则有哪些？边界怎么处理？

**回答要点**：
- 规则：只能指派同租户的活跃用户（`IsActiveUserInTenantAsync`）；Completed / Cancelled / Archived 不可指派也不可解绑；空 GUID 校验失败；工单不存在、跨租户返回明确错误；重复指派同一人、解绑未指派任务是幂等 no-op。
- 创建时也可带 `assignedToUserId`，走同一套校验。
- 测试覆盖：Domain 28 例 + Application 10 例 + E2E 断言。
- 可提一句：原代码 `Unassign` 只拦了 Archived，我发现与 `AssignTo` 不一致后补齐 Completed/Cancelled 并加测试。

### Q9. 多租户是怎么实现的？会不会越权？

**回答要点**：
- 注册时每个用户（除首个 Admin）获得独立 workspace/租户；JWT 携带 `tenantId` claim。
- `TenantMiddleware`：非公开路径必须已认证（否则 401）；已认证但无 tenantId claim → 403；并回写 `X-Tenant-Id` 头。
- 列表查询按 `tenantId` 过滤；按 ID 操作时 Handler 显式比较工单租户与当前租户，不一致返回 `Access denied`；`AssignWorkItemCommand` 还校验负责人属于同租户。
- 局限：没有数据库 RLS，隔离依赖应用层代码；新增功能必须遵守；改进方向是 RLS 或全局过滤器。
- 另外 access token 里的租户信息在 15 分钟内可能滞后（例如管理员调整了用户租户），短 TTL 是一种缓解；敏感变更应吊销 refresh token。

### Q10. JWT 是怎么设计的？为什么 refresh token 要轮换和重放检测？

**回答要点**：
- Access token：HS256，15 分钟，claims 含用户 ID、邮箱、姓名、角色、tenantId、jti；服务端无状态验证。
- Refresh token：不透明随机串，7 天，只存 SHA-256 哈希；每次刷新吊销旧令牌并签发新令牌（轮换）。
- 重放检测：如果已吊销的 refresh token 再次出现，说明可能泄露，吊销该用户全部活跃 refresh token。
- 为什么：短 access 降低泄露窗口；refresh 轮换让旧令牌一次性；哈希存储保护数据库；重放检测提高被盗后的止损能力。
- 取舍：access token 过期前无法主动失效；HS256 适合单体，多服务应换非对称；refresh 轮换需客户端正确处理并发刷新（这是设计注意点）。

### Q11. 为什么选 PBKDF2？密码怎么存？

**回答要点**：
- PBKDF2-HMAC-SHA256，210,000 次迭代，16 字节随机盐，输出固定长度哈希；存储 `算法$迭代次数$盐$哈希`；校验用 `CryptographicOperations.FixedTimeEquals`。
- 为什么不用 MD5/SHA：太快，易被彩虹表/GPU 暴力破解；必须加盐 + 慢哈希。
- 为什么选 PBKDF2：.NET BCL 自带，不增加依赖；存储迭代次数便于将来提高参数或迁移算法。
- 对比 bcrypt/Argon2id：Argon2id 更抗 GPU/ASIC，但需额外库；未来可迁移。参数 210,000 是项目设定，面试时不要编造"OWASP 推荐值"。

### Q12. 为什么把 AutoMapper 移除了？显式映射的代价？

**回答要点**：
- AutoMapper 12.0.1 有 3 个 High 漏洞，修复版改商业许可；继续用有安全与许可风险。
- 改成 `EntityMappings` 静态扩展方法，每个 DTO 显式写字段；映射透明、可调试、可单测，不再依赖反射配置。
- 代价：新增字段要手动同步；DTO 多时样板代码多。可接受，因为本项目 DTO 少且需要可控。

### Q13. 日志脱敏是怎么做的？为什么要做？

**回答要点**：
- 起因：认证路由从 `/api/auth` 变为 `/api/v1/auth`，中间件跳过路径没同步，导致注册/登录的密码与 token 进日志。
- 修复：认证路径不记录请求体、响应体 `[redacted]`；敏感头（Authorization、Cookie、Set-Cookie、X-Auth-Token）掩码；其他 JSON 中 password/token/secret 字段脱敏；重建 Seq 清空旧日志。
- 为什么：日志可被运维/开发查看，泄露等于明文凭证；并提醒用户更换曾暴露的密码。

### Q14. 限流怎么做的？有什么局限？

**回答要点**：
- ASP.NET Core 内置 Rate Limiter，按客户端 IP 分区，滑动窗口：默认 60 秒 100 次、队列 10、分 10 段；超限返回 429 与 `retryAfter`。
- 为什么滑动窗口：比固定窗口更平滑，避免边界突发。
- 局限：单机内存计数，多实例需分布式（Redis）；当前源码未配置 `ForwardedHeaders`，部署在反向代理后限流会按代理 IP 计数，需要在网关层限流或补 `UseForwardedHeaders` 并配置可信代理。
- 已核对：`src` 下搜索 `ForwardedHeaders` / `UseForwardedHeaders` 无结果。

### Q15. 为什么用 jsonb 存标签？标签筛选为什么是精确区分大小写？

**回答要点**：
- 标签少（≤10 个、每个 ≤50 字符）、总随任务读取、无独立生命周期 → 内嵌 `jsonb` 避免关联表；用 `ValueComparer` 保证 EF 能追踪集合变化。
- 筛选：`EF.Functions.JsonContains(w.Tags, json)` 翻译为 `@>`；`ToLower/ILike/List.Contains` 在 jsonb 上无法翻译会 500。
- `@>` 对数组做元素级整体包含，所以 `urgent` 不会匹配 `urgent-2` 或 `URGENT`，是精确且区分大小写；已写入 README 与 E2E。
- 取舍：如果将来需要模糊/不区分大小写/标签统计，应拆成标签表或 `jsonb_array_elements` 方案；当前没有这个需求。

### Q16. 数据库迁移是怎么管理的？这次迁移做了什么？

**回答要点**：
- EF Core Migrations，`Data/Migrations` 下两个：`InitialCreate`、`20261225043940_AddWorkItemAssignment`。
- 本次：`Up` 增加可空 `uuid` 列 `AssignedToUserId` + 复合索引 `(TenantId, AssignedToUserId)`；`Down` 可回滚；`has-pending-model-changes` 无待处理改动；`database update` 已应用；存量数据不受影响。
- 启动时在 Development 环境自动 `MigrateAsync` + Seed；生产建议在发布流水线中显式执行迁移而不是应用启动时自动迁移。
- 为什么 nullable：存量行无需回填；为什么无外键：用户表在 Infrastructure，且"活跃+同租户"是应用层规则。

### Q17. 测试是怎么做的？为什么还写 E2E？

**回答要点**：
- Domain 54 例：纯规则，无 DB；Application 23 例：Moq 仓储/当前用户/UnitOfWork，验证编排、租户、权限；E2E 61 项：真实 HTTP + 容器 + PostgreSQL。
- 为什么不用 InMemory：不验证 SQL 翻译，`jsonb` 问题测不出来。
- 为什么 E2E 不可省：认证、中间件、路由、真实数据库行为只有发请求才能验证；本轮 E2E 还真发现了 `Unassign` 规则不一致。
- 坦白：集成测试（Testcontainers）本轮未跑、CI 未配、E2E 是临时脚本；下一步补齐。

### Q18. 升级 .NET 10 踩了哪些坑？怎么保证回归？

**回答要点**：
- 改 8 个 csproj 的 TFM；集中包版本升级；AutoMapper 移除；Swashbuckle 10 / Microsoft.OpenApi 2.x；Asp.Versioning 10 加 `.AddMvc()`；Dockerfile 复制 `Directory.Packages.props` 并用 .NET 10 基础镜像。
- 漏洞：Respawn 7.0.0 去掉旧传递依赖；显式引用 `Microsoft.Bcl.Cryptography 10.0.16`；扫描清零。
- 回归：干净重建 0 error、38 个测试通过、Swagger 200、容器重建、Admin/User 回归；之后业务功能把测试扩到 77 + 61 E2E。

### Q19. Docker 是怎么做的？生产还差什么？

**回答要点**：
- Compose 三服务：postgres（healthcheck + 卷 + init 脚本）、seq、api（depends_on healthy、环境变量注入连接串与 `JWT__SigningKey`、端口 5000/5001）。
- Dockerfile 多阶段：sdk:10.0 restore/publish → aspnet:10.0 runtime（+curl）；`.dockerignore` 排除构建产物。
- 生产差距：TLS、密钥托管、Seq 认证、非 root、固定镜像 tag、资源限制、监控告警、备份、迁移时机、分布式限流。

### Q20. 这个项目里你觉得最有挑战/最有收获的是什么？

**回答要点（选一个真实例子讲细节）**：
- 例子 A：标签筛选 500——从异常信息看出 EF 无法翻译 `jsonb` 上的 `List.Contains/ToLower/ILike`，查 Npgsql 函数映射，改用 `EF.Functions.JsonContains`，同时把语义变化（精确区分大小写）写进 README 与 E2E 断言。收获：ORM 不是黑盒，要理解翻译边界与数据库类型语义。
- 例子 B：日志泄露——真实路由 `/api/v1/auth` 与跳过路径 `/api/auth` 不一致，密码/token 进日志；修复中间件并清理历史日志。收获：安全是细节，配置与路由要同步审查。
- 例子 C：AutoMapper 漏洞+商业许可 → 移除改显式映射。收获：技术选型要看安全与许可证，不只看开发便利。
- 面试时挑一个讲透，其余一句带过。

### Q21. 如果让你继续做，你会怎么改进？

**回答要点**：
- 统一错误模型：ProblemDetails / ErrorOr，正确映射 404/409；Scalar 替换 Swagger。
- 并发冲突：捕获 `DbUpdateConcurrencyException` → 409 + 重试策略。
- 测试与 CI：运行并扩充 Testcontainers 集成测试，接入 GitHub Actions（build + unit + integration + E2E）。
- 安全：RLS 或全局查询过滤、分布式限流、refresh token 清理任务、密钥轮换。
- 性能与可观测性：压测、指标、日志关联 ID。
- 版本管理：按阶段提交、写清 commit message、推送 GitHub 并在 README 标注底座来源。

### Q22. 为什么用软删除？`Archived` 状态和删除有什么区别？

**回答要点**：
- 软删除：设置 `DeletedAtUtc/DeletedBy`，全局查询过滤自动排除，保留审计与可恢复性；`MarkAsDeleted` 重写后 Archived 不可删除。
- `Archived` 是业务终态：任务归档、不可再修改/指派/流转，但数据仍在正常查询范围内（未被软删除）。
- 区别：Archived 是业务状态，Soft Delete 是数据生命周期；两者规则不同、目的不同。

---

## 七、项目讲述的三个版本

### 7.1 一句话版本

> "我基于一个 MIT 开源任务管理 API 做了二次开发：把 Auth0 认证换成自建 JWT，升级到 .NET 10 并清零依赖漏洞，补上任务指派/解绑与状态机校验，最后用 77 个单元测试和 61 项端到端断言验证通过。"

### 7.2 30 秒版本

> "这是我从一个 MIT 开源任务管理 API 改造来的后端项目。起点是 .NET 8、认证依赖 Auth0、只有基础 CRUD。我做了三件事：第一，把认证换成自建 JWT，PBKDF2 存密码，refresh token 轮换并做重放检测；第二，把 8 个工程升级到 .NET 10，移除有漏洞的 AutoMapper，漏洞扫描清零；第三，补了任务指派/解绑、6 状态状态机校验和标签/负责人筛选，并配了数据库迁移。现在 Domain 54 + Application 23 个单测、61 项 E2E 全部通过，Docker Compose 可以一键跑起来。"

### 7.3 2 分钟版本

> "SmartTaskManagement 是我作品集里的后端项目，底座是一个 MIT 开源的任务管理 API，我在上面做增量改造。
>
> 原始项目是 .NET 8，认证依赖 Auth0，业务只有基础 CRUD。我先补齐了运行环境，用 Docker Compose 把 PostgreSQL 16、Seq 和 API 拉起来。然后解决认证问题：自己实现注册、登录、刷新、登出、当前用户五个接口；密码用 PBKDF2-HMAC-SHA256、21 万次迭代加随机盐；access token 用 HS256、15 分钟；refresh token 只存哈希、7 天有效，每次刷新都轮换，如果已吊销的令牌被重放，就吊销这个用户所有活跃的 refresh token。密钥不写进配置文件，本地用 user-secrets、容器用环境变量。
>
> 接着把 8 个工程升级到 .NET 10。升级时发现 AutoMapper 12.0.1 有三个 High 漏洞、修复版又是商业许可，所以我把它移除，改成显式的 DTO 投影；同时处理了 Respawn 的传递依赖漏洞，最终 NuGet 扫描清零，容器重建后 Swagger 正常。
>
> 业务方面，我补了任务指派和解绑：只能指派同租户的活跃用户，已完成、已取消、已归档的任务不能指派也不能解绑，重复操作是幂等的；状态流转集中在领域服务的一张白名单表里，实体的方法负责改状态、发领域事件、联动取消提醒。持久化上加了迁移，新增可空的负责人列和复合索引。查询方面补了按标签、负责人、状态等筛选，其中标签用 PostgreSQL 的 jsonb 包含运算，这是踩了一个 EF Core 无法翻译的坑之后改的。
>
> 验证上，领域测试 54 个、应用层测试 23 个，还有 61 项针对真实容器和数据库的端到端检查，全部通过。
>
> 这个项目最大的收获是理解了 ORM 的翻译边界、认证的安全细节和迁移的取舍；目前还在补集成测试和 CI，改动也还没有正式提交。"

---

## 八、附录：速查表

### 附录 A · API 端点清单（与代码一致）

基础路径：`/api/v{version}/...`，默认版本 1.0；枚举以字符串传输。

**认证（`AuthController`，路由 `/api/v1/auth`）**

| 方法 | 路径 | 认证 | 说明 |
|---|---|---|---|
| POST | `/api/v1/auth/register` | 匿名 | 注册；首个账号为 Admin 并进入默认租户，后续为 User 并创建自己的 workspace（可传 `workspaceName`）；成功 201，邮箱已存在 409，其余 400 |
| POST | `/api/v1/auth/login` | 匿名 | 邮箱 + 密码换取 access token + refresh token；失败 401 |
| POST | `/api/v1/auth/refresh` | 匿名 | 用 refresh token 换取新令牌并轮换旧令牌 |
| POST | `/api/v1/auth/logout` | 匿名 | 吊销传入的 refresh token |
| GET | `/api/v1/auth/me` | Bearer | 当前用户信息 |

**工作项（`WorkItemsController`，路由 `/api/v1/WorkItems`，大小写不敏感）**

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/api/v1/WorkItems/{id}` | 按 ID 查询 |
| GET | `/api/v1/WorkItems` | 分页列表；查询参数 `pagination.PageNumber`、`pagination.PageSize`、`sorting.Field`、`sorting.Direction`、`filtering.Field`、`filtering.Operator`、`filtering.Value` |
| POST | `/api/v1/WorkItems` | 创建；可选 `assignedToUserId` 必须为同租户活跃用户；成功 201 |
| PUT | `/api/v1/WorkItems/{id}` | 更新基础信息（Archived 不可改） |
| DELETE | `/api/v1/WorkItems/{id}` | 软删除；**仅 Admin** |
| PATCH | `/api/v1/WorkItems/{id}/state` | 状态流转，body `{ "newState": "InProgress", "actualHours": 可选 }` |
| PUT | `/api/v1/WorkItems/{id}/assignee` | 指派/解绑，body `{ "assigneeUserId": "<guid>" }`，`null` 为解绑 |
| GET | `/api/v1/WorkItems/{id}/reminders` | 查询工单的提醒，可选 `status` |
| POST | `/api/v1/WorkItems/{id}/reminders` | 新增提醒 |
| GET | `/api/v1/WorkItems/overdue` | 当前租户的逾期工单，可选 `priority` |

**租户（`TenantsController`，`[Authorize(Roles = "Admin")]`）**：`GET /api/v1/Tenants/{id}`、`GET /api/v1/Tenants/current`、`POST /api/v1/Tenants`。

**提醒（`RemindersController`）**：`POST /api/v1/Reminders/{id}/trigger`（Admin）、`PUT /api/v1/Reminders/{id}/reschedule`、`DELETE /api/v1/Reminders/{id}`（Admin）、`GET /api/v1/Reminders/due`（Admin）。

**其他**：`/health`、`/health/ready`、`/health/live`；Swagger UI `/swagger`（仅 Development）；Hangfire Dashboard `/hangfire`（Admin 可写，非 Admin 只读）；根路径 `/` 重定向到 `/swagger`。

### 附录 B · 状态机规则

```text
Draft        → InProgress / OnHold / Cancelled / Archived
InProgress   → Completed / OnHold / Cancelled / Archived / Draft
Completed    → Archived / Draft / InProgress
OnHold       → InProgress / Cancelled / Archived
Cancelled    → Draft / Archived
Archived     → 终态（不允许任何流转）
```

- 非法流转：400 `success:false`，`message` 形如 `Cannot transition from Draft to Completed`。
- 联动：`Complete` / `Archive` / `Cancel` 会取消所有待发送提醒；`Complete` 记录完成时间与实际工时；`Reopen` 清空完成时间。
- 实体防御：Archived 不可 Update / AddTag / RemoveTag / AddReminder / RemoveReminder / MarkAsDeleted / Start / Complete / Hold / Cancel / Reopen / Assign / Unassign。

### 附录 C · 指派/解绑规则

| 场景 | 结果 |
|---|---|
| 指派同租户活跃用户 | 成功，写入 `AssignedToUserId`，更新审计字段 |
| 指派同一负责人 | 幂等 no-op，返回成功 |
| 指派给其他用户 | 覆盖原负责人 |
| 指派给不同租户 / 非活跃 / 不存在用户 | 失败 `Assignee must be an active user in the same tenant` |
| 负责人 ID 为空 GUID | 校验失败（Validator） |
| 工单不存在 / 跨租户 | 失败（`Work item not found` / `Access denied`） |
| 解绑已指派工单 | 成功，清空负责人 |
| 解绑未指派工单 | 幂等 no-op |
| 对 Completed / Cancelled / Archived 工单指派 | 失败 `Cannot assign a work item in {State} state` / `Cannot assign an archived work item` |
| 对 Completed / Cancelled / Archived 工单解绑 | 失败 `Cannot unassign a work item in {State} state` / `Cannot unassign an archived work item` |

### 附录 D · 查询筛选与排序

| `filtering.Field`（忽略大小写） | 支持的操作符 | 说明 |
|---|---|---|
| `title` | Contains / StartsWith / Equals | 标题字符串匹配 |
| `state` | — | 枚举名，忽略大小写 |
| `priority` | — | 枚举名，忽略大小写 |
| `dueDate` | GreaterThan / LessThan / Equals | 日期比较 |
| `tag` / `tags` | 忽略 | 精确、区分大小写；`EF.Functions.JsonContains` → `jsonb @>` |
| `assignedTo` / `assignedToUserId` / `assignee` / `assigneeId` | Equals / Contains | GUID 精确匹配；`unassigned` / `null` 查未指派；其他值返回空集 |

- 未知字段：忽略该筛选条件，返回未过滤结果。
- 排序字段：`title`、`priority`、`dueDate`、`createdAt`、`state`；方向 `Ascending` / `Descending`（默认降序）；未知字段回退为 `CreatedAtUtc` 降序。
- 分页参数默认值（`PaginationRequest`，已核对源码）：`PageNumber` 默认 1、小于 1 取 1；`PageSize` 默认 20、最大 100、小于 1 取 1；`Skip = (PageNumber - 1) * PageSize`。

### 附录 E · 关键配置与默认值

| 配置 | 默认值 / 说明 |
|---|---|
| `Jwt:Issuer` / `Jwt:Audience` | `SmartTaskManagement` |
| `Jwt:AccessTokenMinutes` | 15 |
| `Jwt:RefreshTokenDays` | 7 |
| `Jwt:ClockSkewSeconds` | 30 |
| `Jwt:SigningKey` | 不写入 appsettings；本地 user-secrets，容器环境变量 `JWT_KEY` |
| `RateLimiting:PermitLimit` | 100 |
| `RateLimiting:Window` | 60（秒） |
| `RateLimiting:QueueLimit` | 10 |
| CORS `Cors:AllowedOrigins` | 默认 `http://localhost:3000`、`http://localhost:4200` |
| API 版本 | 默认 1.0；URL 段 / `X-Api-Version` / `api-version` |
| 密码哈希 | PBKDF2-HMAC-SHA256，210,000 次迭代，16 字节盐 |
| API 容器端口 | 5000（另映射 5001） |
| Seq | 5341（摄入）、8081（UI） |
| PostgreSQL | 5432，库 `SmartTaskManagement`、`Hangfire` |
| Docker 镜像 | 构建 `sdk:10.0` → 运行 `aspnet:10.0`；数据库 `postgres:16-alpine`；Seq `datalust/seq:latest` |

### 附录 F · 代码地图（面试前快速回忆）

| 关注点 | 文件 |
|---|---|
| 领域实体与规则 | `src/SmartTaskManagement.Domain/Entities/WorkItem.cs` |
| 状态机 / 进度 / 提醒排期 | `src/SmartTaskManagement.Domain/Services/WorkItemDomainService.cs` |
| 枚举 | `src/SmartTaskManagement.Domain/Enums/WorkItemState.cs`、`WorkItemPriority.cs` |
| 指派命令 | `src/SmartTaskManagement.Application/Features/WorkItems/Commands/AssignWorkItem/AssignWorkItemCommand.cs` |
| 状态变更命令 | `src/SmartTaskManagement.Application/Features/WorkItems/Commands/ChangeWorkItemState/ChangeWorkItemStateCommand.cs` |
| 创建命令 | `src/SmartTaskManagement.Application/Features/WorkItems/Commands/CreateWorkItem/CreateWorkItemCommand.cs` |
| 列表查询 | `src/SmartTaskManagement.Application/Features/WorkItems/Queries/ListWorkItems/ListWorkItemsQuery.cs` |
| DTO 与显式映射 | `.../Dtos/WorkItemDto.cs`、`src/SmartTaskManagement.Application/Mappings/EntityMappings.cs` |
| 管道行为注册 | `src/SmartTaskManagement.Application/DependencyInjection.cs` |
| 授权行为 | `src/SmartTaskManagement.Application/Common/Behaviors/AuthorizationBehavior.cs` |
| 事务行为 | `src/SmartTaskManagement.Application/Common/Behaviors/TransactionBehavior.cs` |
| 仓储查询 / 筛选 / 排序 | `src/SmartTaskManagement.Infrastructure/Repositories/WorkItemRepository.cs` |
| EF 映射 | `src/SmartTaskManagement.Infrastructure/Data/Configuration/WorkItemConfiguration.cs` |
| 迁移 | `src/SmartTaskManagement.Infrastructure/Data/Migrations/20261223142059_InitialCreate.cs`、`20261225043940_AddWorkItemAssignment.cs` |
| 控制器 | `src/SmartTaskManagement.API/Controllers/WorkItemsController.cs`、`AuthController.cs` |
| API 基类与结果转换 | `src/SmartTaskManagement.API/Controllers/Base/ApiControllerBase.cs` |
| 认证服务与哈希 | `src/SmartTaskManagement.Infrastructure/Authentication/AuthService.cs`、`Pbkdf2PasswordHasher.cs`、`JwtTokenService.cs`、`JwtSettings.cs` |
| 中间件 | `src/SmartTaskManagement.API/Middleware/TenantMiddleware.cs`、`RequestResponseLoggingMiddleware.cs`、`GlobalExceptionHandlerMiddleware.cs` |
| 启动与 DI | `src/SmartTaskManagement.API/Program.cs`、`Extensions/ServiceCollectionExtensions.cs`、`src/SmartTaskManagement.Infrastructure/DependencyInjection.cs` |
| 容器 | `docker-compose.yml`、`Dockerfile`、`.dockerignore` |
| 依赖版本 | `Directory.Packages.props` |
| 文档 | `README.md`、`docs/PROGRESS.md` |
| 测试 | `tests/SmartTaskManagement.Domain.UnitTests/**`、`tests/SmartTaskManagement.Application.UnitTests/**` |
| E2E 脚本 | `.workbuddy-ai/tmp/e2e_assign.py`（临时目录，未入库） |

### 附录 G · 待补充清单（面试前请补齐或删除）

1. ~~Testcontainers 集成测试的运行结果与耗时~~ → 已补齐：133/133 通过，CI 托管 runner 约 1 分 40 秒（见 5.6）
2. ~~CI 流水线是否配置、链接与最近一次结果~~ → 已配置并成功：run #51794695646
3. ~~GitHub 仓库链接与提交记录/PR~~ → https://github.com/yyr7s/smart-task-management-api ，commit `7303b71`
4. (待补充：并发修改同一工单的实测结果)
5. (待补充：性能压测数据——QPS、P50/P99、数据规模)
6. (待补充：生产环境部署情况；目前仅本地 Docker Compose)
7. (待补充：如果被问到"为什么从 .NET 8 升到 .NET 10 而不是 .NET 9"，可答：.NET 10 是当前 LTS，直接升到 LTS 避免二次升级；请按真实动机核对)
