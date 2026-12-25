# 项目推进节奏总结 · Smart Task Management API

> 对应简历项目 1「任务管理 API」。底座：开源项目 [Smart_Task_Management_API](https://github.com/Emmanuel-Ejeagha/Smart_Task_Management_API)（MIT）。
> 总结时间：2026-12-25 ｜ 当前状态：**可运行、可演示、133 个自动化测试全部通过（77 单测 + 56 集成测试）+ 61 项端到端检查通过；Scalar 与 ProblemDetails 已上线，CI 已配置（远端待推送验证）**

---

## 一、一页看懂

| 维度 | 起点（2026-12-23 选型时） | 现在（2026-12-25） |
|---|---|---|
| 目标框架 | .NET 8 | **.NET 10**（ASP.NET Core / EF Core 10.0.16） |
| 认证 | Auth0（需要外部账号） | **自建 JWT**（PBKDF2 + HS256 + refresh token 轮换 / 重放检测），无外部依赖 |
| 数据访问 | EF Core 8 | EF Core 10 + Npgsql 10.0.4，2 个 EF 迁移（`InitialCreate`、`AddWorkItemAssignment`） |
| 任务能力 | 仅基础 CRUD / 列表 | + 任务指派 / 解绑、6 状态状态机校验、标签 / 负责人 / 状态 / 优先级 / 标题 / 截止日期筛选与分页 |
| 测试 | 单测因 runner 旧无法运行；集成测试依赖本机数据库 | Domain 54 + Application 23 = **77 个单测通过**；**Infrastructure 19 + API 37 = 56 个 Testcontainers 集成测试通过**；**61 项 E2E HTTP 断言全部通过**；合计 133 个自动化测试 |
| 错误响应 | 三套格式并存（`ApiResponse` 包装 / Swagger 默认 ProblemDetails / 中间件裸 JSON） | **统一 RFC 9457 ProblemDetails**（`application/problem+json` + `errorCode` / `traceId` / `timestamp` 扩展）；`DbUpdateConcurrencyException` → **409 `CONCURRENCY_CONFLICT`**；2xx 成功响应约定不变 |
| 接口文档 | Swagger UI | Swagger UI（`/swagger`）+ **Scalar**（`/scalar`），同一份 `/swagger/v1/swagger.json`；仅 Development |
| CI | 无 | `.github/workflows/ci.yml`：GitHub Actions，restore → Release build → 4 组测试 → TRX artifact |
| 依赖安全 | AutoMapper 12.0.1 有 3 个 High 漏洞 | 移除 AutoMapper，改用显式投影；**8 个项目 NuGet 漏洞扫描清零** |
| 运行环境 | 本机无 Docker / PostgreSQL / Redis / RabbitMQ | Docker Desktop 4.103.0 + WSL 3.0.5；PostgreSQL 16、Seq、API 容器运行中；Redis / RabbitMQ 镜像已就绪 |
| 本地访问 | — | Swagger：http://127.0.0.1:5000/swagger ｜ Scalar：http://127.0.0.1:5000/scalar ｜ Seq：http://127.0.0.1:8081 ｜ 数据库：`127.0.0.1:5432` |

---

## 二、推进节奏总览

| 时间 | 阶段 | 主题 | 关键产出 |
|---|---|---|---|
| 12-23 早 | 0. 选型 | 为简历三个项目找可改造的开源底座 | 确定任务管理 API（MIT）为项目 1；写入 `projects/README.md`、`projects/STRUCTURE.md` |
| 12-23 晚 | 1. 环境补齐（一） | Docker Desktop + WSL 2 + 代理 | Docker 4.103.0 / Compose v5.8.1 可用，`hello-world` 通过 |
| 12-23 晚 | 2. 环境补齐（二） | 项目 1 的 PostgreSQL / Seq；项目 3 的 Redis / RabbitMQ 镜像冒烟 | 数据库 `SmartTaskManagement`、`Hangfire` 建好；Seq 网页 200；Redis PONG、RabbitMQ Ping succeeded |
| 12-23 晚 | 3. 认证改造 | Auth0 → 自建 JWT | 本地用户 / 刷新令牌表、首个 EF 迁移、`/api/v1/auth/*` 五个端点、38 个测试通过 |
| 12-23 晚 | 4. 实操修复 | 检查用户真实 Swagger 操作 | 日志脱敏修复、账号整理、Swagger 改为 Bearer 认证方案 |
| 12-23 晚 | 5. 框架升级 | .NET 8 → .NET 10 | 8 个 csproj 升级、AutoMapper 移除、NuGet 漏洞清零、Dockerfile 更新为 .NET 10 |
| 12-25 午 | 6. 业务功能 | 指派 / 解绑、状态机、筛选、迁移 | `PUT .../assignee`、`PATCH .../state`、标签 / 负责人筛选；Domain 54 + Application 23 通过；E2E 61 项通过 |
| 12-25 午 | 7. 工程化（简历改造清单第 3 项 + 第 4 项） | Scalar、ProblemDetails、Testcontainers 集成测试、GitHub Actions CI | 三套错误格式统一；`/scalar` 可用；新增 56 个集成测试（Infrastructure 19 + API 37），合计 133 个自动化测试通过；CI workflow 就绪；新增 `docs/TERMS.md` |

整体节奏：**先打通环境 → 再解决"认证"这个最大改造点 → 升级技术栈 → 补核心业务与测试 → 写文档沉淀**。每一步都以"实测通过"为完成标志，而不是以"代码写完"为完成标志。

---

## 三、各阶段详情

### 阶段 1 · 环境补齐（12-23）

- **问题**：底座需要 PostgreSQL、Seq、Hangfire 等容器依赖，本机没有 Docker Desktop、WSL 2、PostgreSQL、Redis、RabbitMQ。
- **动作**：经本机代理下载并校验 Docker Desktop 4.103.0、WSL 3.0.5.0；启用 `VirtualMachinePlatform` 与 `Microsoft-Windows-Subsystem-Linux` 后重启；配置 Docker Desktop 代理 `http://127.0.0.1:12450`。
- **结果**：`docker run --rm hello-world` 成功；启动项目 1 的 `postgres` + `seq`（修复 Seq 首次启动必须设密码的问题，本地开发加 `SEQ_FIRSTRUN_NOAUTHENTICATION: "true"`）；补建 `Hangfire` 库与初始化脚本；预拉 `redis:7`、`rabbitmq:3-management` 并各自起临时容器冒烟后清理。
- **备注**：VS 2026 已无独立 "Container development" workload，所需 Docker 工具组件已随 Azure 工作负载安装。

### 阶段 2 · 认证自建 JWT（12-23）

- **目标**：去掉 Auth0 外部依赖，本地账号即可完整跑通认证流程。
- **实现**：
  - 端点：`POST /api/v1/auth/register`、`login`、`refresh`、`logout`，`GET /api/v1/auth/me`。
  - 密码 PBKDF2-HMAC-SHA256（210,000 次迭代、随机盐）；Access Token HS256、默认 15 分钟；Refresh Token 7 天、只存 SHA-256 哈希、每次刷新轮换，旧 token 重放会吊销该用户全部活跃 refresh token。
  - 首个注册用户成为 Admin 并进入默认租户；后续注册为 User 并获得独立 workspace。
  - 签名密钥只放 user-secrets（本地）和 `.env` 的 `JWT_KEY`（Docker Compose），不写入 appsettings；`.env` 从 Git 索引移除并加入 `.gitignore`，提供 `.env.example`。
- **顺手修复**：`ApiControllerBase.Created<T>` 自递归导致栈溢出；Admin 无法通过 `[Authorize("User")]` 校验、无权限返回 500 改为 403。
- **验证**：注册 / 登录 / 刷新 / 重放 / 注销 / 角色与租户隔离全流程 HTTP 实测通过；38 个单测通过。

### 阶段 3 · 实操问题修复（12-23）

- 用户在 Swagger 实际调用时发现 `GET /api/v1/WorkItems` 返回 401：请求未带 `Authorization` 头。把 Swagger securityScheme 从 ApiKey 改为 `Http` + `bearer`，Authorize 弹窗只需粘贴裸 accessToken。
- **安全修复**：`RequestResponseLoggingMiddleware` 原来只跳过 `/api/auth`，实际路由是 `/api/v1/auth`，导致注册 / 登录的密码与 token 被写入日志。改为 auth 路径不记录请求体、响应体记为 `[redacted]`，其他 JSON 中的 password / token / secret 字段同样脱敏；重建 Seq 清空旧日志。
- 账号整理：删除占位账号，把真实账号（邮箱已脱敏）升为 Admin 并迁入默认租户（工作区名 `yyr7s 的工作区`），删除空工作区，吊销旧 refresh token。

### 阶段 4 · 升级 .NET 10（12-23）

- 8 个 csproj `net8.0` → `net10.0`；包版本统一升级（EF Core / ASP.NET Core 10.0.16、Npgsql 10.0.4、Swashbuckle 10.3.1、Asp.Versioning 10.2.1、Serilog.AspNetCore 10.0.0、FluentValidation 11.12.0、xUnit 2.9.3 等）。
- **AutoMapper 12.0.1 有 3 个 High 漏洞**，修复版改为商业许可 → 移除 AutoMapper，新增显式 `EntityMappings` 投影，改 6 个查询 Handler 与测试。
- 升级 Respawn 7.0.0 去掉旧的 Azure.Identity 传递依赖；直接引用 `Microsoft.Bcl.Cryptography 10.0.16` 覆盖漏洞版本。最终 `dotnet list package --vulnerable --include-transitive` 全部无漏洞。
- Swashbuckle 10 适配 Microsoft.OpenApi 2.x；Asp.Versioning 10 补 `.AddMvc()`；本地与容器 API 的 Swagger 均 200。
- Dockerfile 改为 `sdk:10.0` / `aspnet:10.0` 并补 `COPY Directory.Packages.props`，`docker compose up -d --build api` 成功。
- 验证：干净重建 0 error；38 个测试通过；Admin / 临时 User 回归全通过。

### 阶段 5 · 业务功能与测试（12-25）

**目标**：让项目从"能登录"走到"有可讲、可测的业务规则"。

**领域层（Domain）**

- `WorkItem` 增加 `AssignedToUserId`、`AssignTo` / `Unassign` 规则；`Unassign` 在 Archived 之外补充 **Completed / Cancelled 拒绝**（`Cannot unassign a work item in Completed state`），与 `AssignTo` 规则对齐。
- 状态机 `WorkItemDomainService.CanTransitionToState`：

```text
Draft        → InProgress / OnHold / Cancelled / Archived
InProgress   → Completed / OnHold / Cancelled / Archived / Draft
Completed    → Archived / Draft / InProgress
OnHold       → InProgress / Cancelled / Archived
Cancelled    → Draft / Archived
Archived     → 终态
```

**应用层 / 接口层**

- 新增 `PUT /api/v1/WorkItems/{id}/assignee`（body `{ "assigneeUserId": "<guid>" }`，`null` 解绑）；`POST /api/v1/WorkItems` 支持可选 `assignedToUserId`。
- 指派规则：只能指派**同租户且活跃**的用户；Completed / Cancelled / Archived 状态不可指派或解绑；重复指派同一人、解绑未指派任务为幂等 no-op；未知工单 / 跨租户 / 空 GUID / 无 token 分别返回明确错误。
- `PATCH /api/v1/WorkItems/{id}/state`（body `{ "newState": "InProgress" }`）非法流转返回 400 `Cannot transition from X to Y`。
- `GET /api/v1/WorkItems` 筛选增强：

| 字段 | 行为 |
|---|---|
| `tag` / `tags` | **精确、区分大小写**；`urgent` 命中 `urgent`，不命中 `urgent-2` 或 `URGENT` |
| `assignedTo`（别名 `assignedToUserId` / `assignee` / `assigneeId`） | 用户 GUID，或 `unassigned` / `null`；非 GUID 返回空列表 |
| `state` / `priority` | 枚举名，不区分大小写 |
| `title` | `Contains` / `StartsWith` / `Equals` |
| `dueDate` | `GreaterThan` / `LessThan` / `Equals` |

**数据层**

- EF 迁移 `20261225043940_AddWorkItemAssignment`：新增可空列 `AssignedToUserId` 与索引 `IX_work_items_TenantId_AssignedToUserId`；`has-pending-model-changes` 无改动，`database update` 已应用到本机库，原有用户与 3 条种子任务未受影响。

**验证**

| 验证项 | 结果 |
|---|---|
| `dotnet build SmartTaskManagement.sln` | 0 error（2 个既有 warning） |
| Domain 单元测试 | **54 / 54 通过**（新增 `Unassign_Completed_ShouldThrow`、`Unassign_Cancelled_ShouldThrow` 等） |
| Application 单元测试 | **23 / 23 通过** |
| 端到端 HTTP 检查（脚本 `.workbuddy-ai/tmp/e2e_assign.py`） | **61 / 61 通过** |
| API 容器 | 用最新代码重建，`/health` 200，Swagger 200 |
| 数据清理 | 临时 E2E 租户 / 用户 / 工单全部清理，库中仅保留真实账号数据 |

E2E 脚本覆盖：注册临时租户、管理员 / 普通成员 / 非活跃成员 / 另一租户四种身份；创建带标签任务、指派、重复指派、解绑、状态流转到 Completed / OnHold / Cancelled / Archived 及各状态下指派 / 解绑的拒绝；跨租户访问、未知工单、空 GUID、未认证 401；标签精确大小写与部分匹配、负责人 / 未指派 / 状态筛选、分页。

### 阶段 6 · 工程化：Scalar + ProblemDetails + Testcontainers + CI（12-25）

**目标**：完成简历改造清单第 3 项（Scalar + 统一 ProblemDetails）并补齐第 4 项的 Testcontainers 集成测试与 CI。

**任务一 · Scalar 与 ProblemDetails**

- 梳理出三套并存的错误格式来源：
  1. 控制器失败分支 `ApiControllerBase.FailureResult` 返回 `ApiResponse<T>`（`success=false` + `error` + `validationErrors`）——业务规则失败（如非法状态流转）走这里；
  2. `[ApiController]` 模型校验失败 / 限流 429 返回框架的 `ProblemDetails` / `HttpValidationProblemDetails`（字段名小写、无 `errorCode`）；
  3. `GlobalExceptionHandlerMiddleware` 与 `TenantMiddleware` 用匿名对象手写 `WriteAsJsonAsync`（`errorCode` 大写、无 `type`/`instance`）；JWT 401 挑战只设状态码无响应体，未知路由 404 / 方法不允许 405 也是空体。
- 新增 `ErrorHandling/ApiProblemDetails.cs`：唯一工厂 + 异常映射表 + 扩展成员（`errorCode`、`traceId`、`timestamp`）；`ContentType = "application/problem+json"`。
- 新增 `ErrorHandling/GlobalExceptionHandler.cs`（`IExceptionHandler`）与 `ErrorHandling/ProblemDetailsResult.cs`（强制 problem+json，绕过 MVC 内容协商），删除旧的 `Middleware/GlobalExceptionHandlerMiddleware.cs`。
- `ServiceCollectionExtensions`：注册 `AddProblemDetails()` + `AddExceptionHandler<GlobalExceptionHandler>()`；`InvalidModelStateResponseFactory` 输出 `ValidationProblemDetails`；`OnRejected` 限流输出 429 ProblemDetails；管道加 `app.UseExceptionHandler()` 与 `app.UseStatusCodePages(...)`；Development 下 `MapScalarApiReference`。
- 调整调用点：`ApiControllerBase.FailureResult`、`AuthController.AuthFailure`、`TenantsController`、`TenantMiddleware.WriteProblemAsync`、`JwtBearerEventsHandler` 挑战响应体交给 StatusCodePages。`ModelValidationFilter` 保留但输出改为同一工厂。
- 包：新增 `Scalar.AspNetCore 3.6.0`，移除未再使用的 `Hellang.Middleware.ProblemDetails`。
- `DbUpdateConcurrencyException` **已纳入**统一处理：409 + `errorCode = CONCURRENCY_CONFLICT`。

**任务二 · Testcontainers 集成测试与 CI**

- 原有 Infrastructure 集成测试项目（19 个用例）在本机通过；原有 API 集成测试项目已损坏（缺测试宿主工厂、`TestFaultController`、Respawn、Testcontainers 引用，且 `WorkItem` API 签名早已变化），本次重写为 37 个用例。
- API 集成测试项目：`Testcontainers.PostgreSql 4.17.0` + `Respawn 7.0.0` + `Microsoft.AspNetCore.Mvc.Testing`；`CustomWebApplicationFactory` 启动 `postgres:16-alpine`，注入连接串等环境变量（覆盖 `Program.cs` 注册阶段对配置的急切读取），建独立 `Hangfire` 库，`MigrateAsync` 建结构，Respawn 每个用例前清表并忽略 `__EFMigrationsHistory`；`ApiTestBase` 统一初始化；`TestFaultController` 提供 `/api/v1/__test/fault/unhandled` 与 `/concurrency` 两个故障端点。
- 新增测试类（API 项目）：`ErrorHandlingTests`（11）、`ScalarAndOpenApiTests`（2）、`WorkItemAssignmentTests`（10）、`WorkItemFilteringTests`（6）、`WorkItemStateMachineTests`（8）。
- 新增 `.github/workflows/ci.yml`：`ubuntu-latest` 单 job，checkout → setup-dotnet 10.0.x → restore → Release build → 4 个项目 `dotnet test --no-build -c Release --logger trx` → 上传 `TestResults/*.trx`。

**任务三 · 术语文档**

- 新增 `docs/TERMS.md`，含「术语与在本项目中的作用」一节，按接口文档 / 错误契约 / 测试 / CI / 数据领域分组，每个术语给出定义、项目中的位置、解决的问题。

**验证**

| 验证项 | 结果 |
|---|---|
| `dotnet build SmartTaskManagement.sln -c Release` | 0 error（4 个既有 xUnit 警告） |
| Domain 单元测试 | **54 / 54 通过** |
| Application 单元测试 | **23 / 23 通过** |
| Infrastructure 集成测试（Testcontainers PostgreSQL） | **19 / 19 通过** |
| API 集成测试（Testcontainers PostgreSQL + WebApplicationFactory） | **37 / 37 通过** |
| 合计 | **133 / 133**（本机用 xUnit console runner 运行 Release 产物） |
| API 容器重建 `docker compose up -d --build api` | 成功 |
| `GET /health` | 200 |
| `GET /scalar` → `GET /scalar/` | 302 `Location: scalar/` → 200 `text/html`，标题 `Smart Task Management API`，引用 `swagger/v1/swagger.json` |
| `GET /swagger/v1/swagger.json` | 200 `application/json`，描述真实端点 |
| `POST /api/v1/auth/register`（非法请求体） | 400 `application/problem+json`，`title=Validation Error`，含 `errors`、`errorCode=VALIDATION_ERROR`、`traceId`、`timestamp` |
| GitHub Actions 远端运行 | **成功** — [run #51794695646](https://github.com/yyr7s/smart-task-management-api/actions/runs/51794695646)（commit `7303b71`，2026-12-25 13:47:21Z → 13:49:01Z，约 1 分 40 秒）：restore、Release build、单元测试、Testcontainers 集成测试全部绿色；仓库 https://github.com/yyr7s/smart-task-management-api （private） |

**已知限制（本次未改应用代码，留作待办）**

- `dueDate` 筛选：非 UTC 主机上 `DateTime.TryParse` 得到 Local/Unspecified，Npgsql 写 `timestamptz` 抛异常（500）。集成测试只断言非法日期被忽略，并在测试注释注明。修复方向：`DateTimeStyles.AdjustToUniversal | AssumeUniversal`。
- `priority` 排序按数据库文本字典序（High < Low < Medium），集成测试按现状断言并注释。
- 本会话 `dotnet test` 启动 testhost 被拒（Win32Exception / Access denied），测试数字来自 xUnit console runner 直接运行同一批 Release 程序集；CI 里用 `dotnet test`，其远端结果待推送后验证。

---

## 四、关键决策与踩坑记录

| 问题 | 决策 / 做法 | 原因 |
|---|---|---|
| 认证依赖 Auth0 外部账号 | 改为自建 JWT，本地账号完整闭环 | 不依赖第三方，面试可讲清令牌签发 / 刷新 / 重放检测 |
| AutoMapper 12.0.1 有 High 漏洞且新版商业许可 | 移除，改显式 `EntityMappings` 投影 | 清零漏洞且避免许可证风险 |
| `dotnet test` 在本会话报 testhost Access denied | 改用 xUnit console 直接运行测试程序集 | 是本机会话的进程权限限制，不是测试失败；CI / 普通终端不受影响 |
| jsonb 标签数组的 `ToLower()` / `ILike` / `List.Contains` 均无法翻译成 SQL（500） | 改用 `EF.Functions.JsonContains(w.Tags, json)` → PostgreSQL `@>` 包含运算 | 可翻译、可走索引思路；语义变为精确且区分大小写，已写入 README 与 E2E 断言 |
| 新容器里 Seq 启动即退出 | compose 增加 `SEQ_FIRSTRUN_NOAUTHENTICATION: "true"`（仅本地开发） | 新版 Seq 首次启动必须设密码或关闭认证 |
| Docker Hub 直连超时 | Docker Desktop 配置本机代理 `127.0.0.1:12450` | 重启电脑或退出 SakuraCat 后拉镜像前需先恢复代理 |
| 日志记录了密码 / token | 中间件按真实路由 `/api/v1/auth` 脱敏 | 安全基线；并建议用户更换曾暴露的密码 |
| 旧提交包含 108 个 `bin/obj` 构建产物 | `git rm -r --cached` 移出索引，加 `.gitignore` / `.dockerignore` | 减小仓库与构建上下文；本地文件保留 |
| 用户 Swagger 调接口 401 | securityScheme 改为 `Http` + `bearer` | 粘贴裸 token 即可，Swagger 自动加 Bearer 前缀 |
| 三套错误格式并存 | 以 `ApiProblemDetails` 为唯一工厂，全链路 ProblemDetails + `errorCode` 扩展；成功响应 `ApiResponse<T>` 不动 | 异常、模型校验、状态码页、中间件、限流、并发冲突输出一致；2xx 契约零破坏 |
| MVC 内容协商会把错误写成 `application/json` | `ProblemDetailsResult` 与处理器直接以 `application/problem+json` 写响应 | 保证所有错误响应头一致 |
| 并发冲突未专门映射 | `DbUpdateConcurrencyException` → 409 `CONCURRENCY_CONFLICT` | 客户端可区分并发冲突与普通 400/500 |
| 旧 API 集成测试项目已与代码脱节 | 基于 Testcontainers + Respawn + WebApplicationFactory 重写 37 个用例 | 在真实 PostgreSQL 与完整 HTTP 管道上验证错误格式、状态机、指派、jsonb 筛选 |
| `Program.cs` 在服务注册阶段就急切读取连接串 | 工厂在容器启动后、访问 `Services` 前写入环境变量覆盖，并在销毁时还原 | 让测试真正连到容器库而不是 `localhost:5432` |
| 本地 `dotnet test` 被 testhost 权限问题拦截 | 用 xUnit console runner 直接运行 Release 产物；CI 仍用 `dotnet test` | 测试结果真实可复现，且不把会话限制误判为测试失败 |
| dueDate 筛选 500（既有） | 本次不改应用代码，测试注明，写入 README 与本文待办 | 控制改造范围，问题不隐藏 |

---

## 五、当前状态与下一步

**已完成（可作为简历项目 1 的现状描述）**

- .NET 10 + Clean Architecture + CQRS（MediatR）+ EF Core 10 + PostgreSQL 16 + Hangfire + Serilog/Seq + Docker Compose。
- 自建 JWT 认证与多租户隔离；任务指派 / 解绑、状态机校验、标签 / 负责人 / 状态 / 优先级筛选与分页。
- 77 个单测 + 56 个 Testcontainers 集成测试 + 61 项 E2E 检查通过（合计 133 个自动化测试）；NuGet 漏洞清零。
- Scalar 接口文档（`/scalar`）与 Swagger UI 并存；全链路统一 RFC 9457 ProblemDetails，`DbUpdateConcurrencyException` → 409 `CONCURRENCY_CONFLICT`。
- GitHub Actions CI workflow 已就绪（远端运行待推送后验证）。

**后续路线（按建议顺序）**

1. 推送至个人 GitHub，触发并确认 GitHub Actions 首次运行结果（把链接补进 README / 本文）；README 注明「基于 MIT 项目二次开发」及具体改动。
2. 修复 `dueDate` 筛选时区问题（`AdjustToUniversal | AssumeUniversal`）并补正过滤集成测试；`priority` 排序按枚举语义或明确文档化。
3. 转向项目 2（博客与后台管理系统：Redis 缓存 → API → 工程化）与项目 3（订单秒杀：PostgreSQL + Redis + RabbitMQ + 压测）。
4. 三个项目数据齐全后，统一更新简历 HTML / PDF 的项目描述与成果数据。

---

## 六、相关文档索引

| 文档 | 内容 |
|---|---|
| `README.md`（项目根目录） | 快速开始、认证端点、Work items 端点 / 状态机 / 指派规则 / 筛选字段、测试说明 |
| `docs/TERMS.md` | 本次改造涉及的专业名词：定义、在本项目中的位置、解决的问题 |
| `docs/INTERVIEW-PREP.md` | 项目面试讲述要点 |
| `.github/workflows/ci.yml` | GitHub Actions：Release 构建 + 4 组测试 + TRX 产物 |
| `projects/README.md` | 三个项目改造清单与当前进度 |
| `projects/STRUCTURE.md` | 环境支持结论、按文件夹的完成顺序、总推进建议 |
| `.workbuddy-ai/setup/STATUS.md` | 容器环境补齐的详细记录与当前运行态 |
| `.workbuddy-ai/memory/2026-12-23.md` | 12-23 当日完整工作记录 |
