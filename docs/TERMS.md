# 术语与在本项目中的作用 · Smart Task Management API

> 本文只解释本次改造（Scalar 接口文档、ProblemDetails 统一错误响应、Testcontainers 集成测试、CI）实际用到的名词。
> 每个名词给出三件事：**一句话定义**、**在本项目中用在哪**、**解决了什么问题 / 起到什么作用**。
> 配套阅读：[`README.md`](../README.md)（接口与测试命令）、[`PROGRESS.md`](PROGRESS.md)（推进记录）、[`INTERVIEW-PREP.md`](INTERVIEW-PREP.md)（面试讲述）。

---

## 一、先看全局：本次改造的四个核心名词

| 名词 | 一句话定义 | 在本项目中用在哪 | 解决了什么问题 / 起到什么作用 |
|---|---|---|---|
| **Scalar** | 一个开源的、现代化的 OpenAPI 文档交互式 UI（单个静态 JS 包 + ASP.NET Core 中间件扩展 `MapScalarApiReference`）。 | `SmartTaskManagement.API` 的 `ServiceCollectionExtensions.UseApiServices()`：仅 Development 环境映射 `/scalar`，标题「Smart Task Management API」，数据源指向 `/swagger/{documentName}/swagger.json`，并预置 `Bearer` 认证方案。 | 替代/补充 Swagger UI，让接口文档可以直接在浏览器里试调；它**只负责展示**，文档内容仍来自项目已有的 OpenAPI JSON，没有另写一套文档。 |
| **ProblemDetails** | RFC 9457（原 RFC 7807）定义的 HTTP 错误响应标准结构：`type`、`title`、`status`、`detail`、`instance` 五个标准成员 + 任意扩展成员，媒体类型 `application/problem+json`。 | `src/SmartTaskManagement.API/ErrorHandling/ApiProblemDetails.cs` 是全项目唯一的错误响应工厂；全局异常处理、模型校验、状态码页、租户中间件、JWT 401、限流 429、控制器失败分支全部经由它输出。 | 把原先并存的「ApiResponse 包装」「Swagger 默认 ProblemDetails」「中间件裸 JSON」三套格式收口成一套；客户端可以按同一结构解析任何非 2xx 响应，并拿到稳定的 `errorCode` 做分支处理。 |
| **Testcontainers** | 一个用代码按需拉起真实依赖（这里是 PostgreSQL 容器）的测试库，测试结束自动销毁；.NET 版为 `Testcontainers.PostgreSql`。 | 两个集成测试项目：`SmartTaskManagement.API.IntegrationTests`（`CustomWebApplicationFactory`）与 `SmartTaskManagement.Infrastructure.IntegrationTests`（`TestDatabaseFixture`）各自用 `new PostgreSqlBuilder("postgres:16-alpine")` 启动一次性数据库。 | 集成测试不再依赖本机已装的 PostgreSQL 或手写连接串，也不污染开发库；在 CI 的全新机器上同样能跑。测试用的是真实 PostgreSQL，jsonb、`xmin` 并发令牌、迁移脚本这些只有真库才能验证的行为才测得准。 |
| **CI（持续集成）** | Continuous Integration：每次 push / pull request 自动在干净环境里构建并跑全部测试的实践。 | `.github/workflows/ci.yml`：GitHub Actions 上单 job `build-and-test`，依次 restore → Release 构建 → Domain / Application 单测 → Infrastructure / API 集成测试 → 上传 trx 结果。 | 把「本地能过」变成「每次改动都自动验证」；任何人提 PR 都能看到构建与测试是否通过，防止回归。本机无法验证 GitHub 远端执行，见文末说明。 |

---

## 二、接口文档与错误响应相关术语

### 2.1 文档与契约

| 名词 | 一句话定义 | 在本项目中用在哪 | 解决了什么问题 / 起到什么作用 |
|---|---|---|---|
| **OpenAPI** | 描述 REST API 的语言无关规范（路径、参数、请求体、响应、安全方案）。 | 项目原有的 `Microsoft.AspNetCore.OpenApi` + Swashbuckle 生成的 `/swagger/v1/swagger.json`；Scalar 读取的正是这份文档。 | 文档与代码同源，控制器上的 `[ProducesResponseType]`、XML 注释就是契约来源；Scalar / Swagger UI / Postman 都消费它。 |
| **Swagger UI** | Swashbuckle 自带的经典 OpenAPI 交互式页面。 | `UseApiServices()` 中 Development 下仍保留 `/swagger`（`RoutePrefix = "swagger"`），与 Scalar 并存。 | 兼容既有使用者与截图；新旧两个入口读同一份 JSON，不会出现文档不一致。 |
| **Scalar 的 `OpenApiRoutePattern`** | 告诉 Scalar 去哪个 URL 拉 OpenAPI 文档的模板。 | `options.WithOpenApiRoutePattern("/swagger/{documentName}/swagger.json")`。 | 把 Scalar 与项目现有文档地址显式绑定，避免默认路径与实际路由不一致导致页面空白。 |
| **`AddPreferredSecuritySchemes` / Bearer** | OpenAPI 的安全方案声明，以及 Scalar 里优先使用的认证方案。 | `options.AddPreferredSecuritySchemes(new[] { "Bearer" })`；文档中的 `securitySchemes` 为 HTTP Bearer。 | 在 Scalar 页面里填入 JWT 后即可试调受保护接口，不必手改请求头。 |
| **Scalar 重定向** | 访问 `/scalar`（无尾斜杠）时服务端 302 到 `/scalar/` 的行为。 | 实测：`GET /scalar` → 302 `Location: scalar/`；`GET /scalar/` → 200 `text/html`。 | 说明 UI 挂载在子路径下，测试断言用相对解析而不是硬编码绝对地址。 |

### 2.2 错误契约

| 名词 | 一句话定义 | 在本项目中用在哪 | 解决了什么问题 / 起到什么作用 |
|---|---|---|---|
| **RFC 7807 / RFC 9457** | Problem Details for HTTP APIs 的两个版本规范（9457 是 7807 的修订版，结构兼容）。 | `ApiProblemDetails` 中 `type` 使用 IETF 规范的 section 链接，如 `rfc9110#15.5.10`（409）、`rfc9110#15.6.1`（500）。 | 错误响应有标准可依，不再自定义字段名；跨语言客户端和网关都能识别。 |
| **`application/problem+json`** | ProblemDetails 的标准媒体类型。 | `ApiProblemDetails.ContentType` 常量；异常处理器、`ProblemDetailsResult`、中间件 `WriteAsJsonAsync(..., contentType: ApiProblemDetails.ContentType)` 全部强制使用它。 | 绕过 MVC 按 `[Produces("application/json")]` 做内容协商可能把错误写成 `application/json` 的问题，保证所有错误响应头一致。 |
| **`type` / `title` / `status` / `detail` / `instance`** | ProblemDetails 的五个标准成员：问题类型 URI、简短标题、HTTP 状态码、面向人的说明、出问题的请求路径。 | `Create(HttpContext, statusCode, detail, title, type, errorCode)` 按状态码填默认值；`instance` 取 `HttpContext.Request.Path`。 | 结构固定：`title` 是稳定的类别名（如 `Validation Error`、`Conflict`），`detail` 是具体说明，`instance` 方便定位请求。 |
| **`errorCode` 扩展成员** | 在标准成员之外加的机器可读错误码，本项目取值为 `VALIDATION_ERROR`、`UNAUTHORIZED`、`FORBIDDEN`、`NOT_FOUND`、`CONFLICT`、`CONCURRENCY_CONFLICT`、`RATE_LIMIT_EXCEEDED`、`INVALID_JSON`、`BAD_REQUEST`、`GENERIC_ERROR`、`INTERNAL_SERVER_ERROR` 等。 | `ApiProblemDetails.Decorate` 统一写入扩展字典；业务规则失败（`ApiControllerBase.FailureResult`）仍返回 HTTP 400，但 `errorCode` 为 `GENERIC_ERROR`（原先的 `error` 字符串保留在 `detail`）。 | 客户端不必解析 `detail` 文案来判断错误类型；新增的并发冲突码 `CONCURRENCY_CONFLICT` 让「别人先改了这条数据」与普通业务冲突可区分。 |
| **`traceId` / `timestamp` 扩展成员** | 排障用的关联标识与错误发生时间（UTC，ISO 8601）。 | `Decorate` 中 `traceId = HttpContext.TraceIdentifier`、`timestamp = DateTime.UtcNow.ToString("O")`。 | 把用户截图里的错误与 Serilog / Seq 日志对上；时间戳便于统计。 |
| **ValidationProblemDetails** | ProblemDetails 的校验失败变体，额外带 `errors: { 字段: [消息…] }`。 | `ApiProblemDetails.Validation(...)` 返回它；`[ApiController]` 的 `InvalidModelStateResponseFactory` 把 `ModelState` 转成 `errors` 字典后输出。 | 模型校验失败与运行时异常走同一套结构；前端可以按字段名展示错误。 |
| **模型校验 / ModelState** | ASP.NET Core 在进入 action 前对请求参数做的校验及结果字典。 | 请求体缺字段、非法枚举值（如 `state: "Bogus"`）、负数工时等都会让 `ModelState` 无效；过滤器返回 400 ValidationProblemDetails。 | 校验失败在进入业务逻辑之前就被统一拦下，响应格式与其他错误一致。 |
| **`IExceptionHandler`** | ASP.NET Core 8+ 的全局异常处理抽象，`TryHandleAsync` 返回是否已处理。 | `ErrorHandling/GlobalExceptionHandler.cs`：`sealed class GlobalExceptionHandler : IExceptionHandler`，由 `services.AddExceptionHandler<GlobalExceptionHandler>()` 注册、`app.UseExceptionHandler()` 接入管道。 | 取代了原先手写的 `GlobalExceptionHandlerMiddleware`；它优先于框架自动的开发者异常页执行，保证异常也输出统一 ProblemDetails。 |
| **异常 → 状态码映射** | 把领域/基础设施异常翻译成 HTTP 语义的规则表。 | `ApiProblemDetails.FromException`：`ValidationException`→400、`NotFoundException`→404、`UnauthorizedException`→401、`ForbiddenException`→403、`DbUpdateConcurrencyException`→409、`BadHttpRequestException`→其状态码、`JsonException`→400、其余→500。 | 业务层不需要知道 HTTP；同一类异常在任何接口上都得到同样的状态码与 `errorCode`。 |
| **`StatusCodePages`** | 对没有响应体的 4xx/5xx（如 401 挑战、404 路由不存在、405 方法不允许）补写响应体的中间件。 | `app.UseStatusCodePages(async statusCodeContext => ...)`：若响应未开始、无内容长度、无内容类型，则用 `ApiProblemDetails.Create(httpContext, response.StatusCode)` 写出。 | 框架自己产生的无体状态码（未知路由 404、错误方法 405、未认证 401）也变成 ProblemDetails，而不是空响应。 |
| **401 Challenge / `WWW-Authenticate`** | 认证失败时框架发出的「请提供凭证」响应头。 | `JwtBearerEventsHandler.OnChallengeHandler`：`HandleResponse()`、状态码 401、`WWW-Authenticate: Bearer`，响应体交给 StatusCodePages 写。 | 保留标准头以符合 HTTP 认证约定，同时错误体与其他 401 一致。 |
| **`DbUpdateConcurrencyException`** | EF Core 在 `SaveChanges` 时发现受影响行数为 0（并发令牌不匹配）抛出的异常。 | 工单的 `RowVersion` 映射到 PostgreSQL 系统列 `xmin`；`FromException` 把它专门映射为 **409**，`errorCode = CONCURRENCY_CONFLICT`，`detail` 提示重新加载后重试。集成测试用测试专用端点 `GET /api/v1/__test/fault/concurrency` 触发并断言。 | 本次已纳入统一错误处理范围：两人同时改同一条工单时，后提交者得到明确的 409 而不是笼统的 500；乐观并发策略对客户端可见。 |
| **乐观并发（Optimistic Concurrency）** | 不加锁，提交时检查数据是否被他人改过，冲突则拒绝。 | `WorkItemConfiguration` 中 `RowVersion` 映射 `xmin`；并发令牌由数据库自动维护。 | 避免长事务锁表；冲突只在真正发生时以 409 暴露。 |
| **开发者异常页（Developer Exception Page）** | Development 环境下框架默认的异常展示；对非 `text/html` 请求它会尝试写 ProblemDetails。 | 项目在 `UseExceptionHandler()` 之前没有依赖它输出；`GlobalExceptionHandler` 先处理了所有异常，所以它的格式不会泄漏到 API 响应里。 | 避免出现「Swagger 调试时一种格式、Postman 调用时另一种格式」的差异。 |
| **`ApiResponse<T>`** | 本项目既有的成功响应包装：`success`、`message`、`data`、`timestamp`。 | `ApiControllerBase.Success(...)` 保持不变，仅成功（2xx）响应使用。 | **既有成功接口约定完全不变**；变化只发生在非 2xx 响应。 |
| **Rate Limiting `OnRejected`** | 限流器拒绝请求时的回调。 | `ServiceCollectionExtensions` 中 `options.OnRejected` 设置 `Retry-After` 头并写 429 ProblemDetails（`errorCode = RATE_LIMIT_EXCEEDED`，扩展 `retryAfter` 秒数；默认 100 次/60 秒、分 10 段）。 | 429 也纳入统一格式，并告知客户端多久后重试。 |
| **Tenant 中间件** | 从 JWT 的 tenant claim 取租户并校验的中间件。 | `Middleware/TenantMiddleware.cs`：公开路径（`/health`、`/swagger`、`/scalar`、`/openapi`、`/api/v1/auth` 等）放行；未认证写 401 `UNAUTHORIZED`，无租户声明写 403 `FORBIDDEN`。 | 多租户隔离的第一道门；它的错误响应也改走 `ApiProblemDetails`。 |

---

## 三、测试相关术语

| 名词 | 一句话定义 | 在本项目中用在哪 | 解决了什么问题 / 起到什么作用 |
|---|---|---|---|
| **单元测试** | 不依赖外部进程/网络的测试，只测一个类或一小段逻辑。 | `Domain.UnitTests`（54 个，覆盖状态机、指派/解绑领域规则）与 `Application.UnitTests`（23 个，覆盖命令/查询处理器与校验）。 | 快速反馈业务规则；不启动容器，CI 里几秒跑完。 |
| **集成测试** | 让多个真实组件（HTTP 管道 + 数据库 + 迁移）一起运行的测试。 | `Infrastructure.IntegrationTests`（19 个）与 `API.IntegrationTests`（37 个）。 | 验证单测测不到的东西：EF 迁移是否真的能建表/建索引、jsonb `@>` 翻译是否正确、并发令牌是否生效、错误响应在真实管道里长什么样。 |
| **Testcontainers `PostgreSqlBuilder`** | 用镜像名（这里是 `postgres:16-alpine`）声明并启动一次性 PostgreSQL 容器的构建器。 | 两个测试项目的容器定义处；启动后通过 `_container.GetConnectionString()` 取随机端口连接串。 | 测试与开发库彻底隔离；镜像版本写死在测试代码里，CI 与本机行为一致。 |
| **容器生命周期（`IAsyncLifetime`）** | xUnit 提供的异步初始化/销毁钩子：`InitializeAsync` / `DisposeAsync`。 | `CustomWebApplicationFactory` 与 `TestDatabaseFixture` 都实现它：初始化时启动容器 → 建 Hangfire 库 → 执行迁移 → 建 Respawner；销毁时停容器、恢复环境变量。 | 整个测试类共享一个容器（快），同时保证用完即销毁、不残留进程。 |
| **EF Core 迁移（`MigrateAsync`）** | 把模型变更以版本化脚本形式应用到数据库的机制。 | 两个测试夹具初始化时都对容器库调用 `dbContext.Database.MigrateAsync()`；`MigrationsTests` 断言空库应用全部迁移且可重复执行、并断言指派相关索引存在。 | 测试库结构由迁移生成，与生产同源；同时顺带验证了迁移脚本本身可用。 |
| **Respawn** | 一个按表删除数据、把数据库重置到「空但结构在」状态的库。 | `Respawner.CreateAsync(_dbConnection, new RespawnerOptions { ... TablesToIgnore = { "__EFMigrationsHistory" } })`；每个测试前 `ResetDatabaseAsync()`。 | 用例间隔离：不重建容器、不重跑迁移（快），又能保证每个测试从干净数据开始；忽略迁移历史表所以不会误删版本记录。 |
| **测试隔离** | 测试之间不共享可变状态、顺序无关、可单独运行。 | 每个测试前 Respawn 清表；每个测试自己种租户/用户/工单数据；容器按测试类独立。 | 消除「单独跑通过、一起跑失败」的偶发问题；并行执行时互不干扰。 |
| **`WebApplicationFactory` / `CustomWebApplicationFactory`** | ASP.NET Core 的进程内测试宿主；本项目派生了 `CustomWebApplicationFactory`。 | `tests/SmartTaskManagement.API.IntegrationTests/WebApplicationFactory/CustomWebApplicationFactory.cs`：在真实 `Program` 上替换连接串等配置，`UseEnvironment("Development")`，并暴露 `ResetDatabaseAsync()`。 | 集成测试通过真实 HTTP 管道（路由、过滤器、中间件、序列化）发请求，不是直接调控制器；因此能验证错误响应格式。 |
| **环境变量覆盖配置** | 用 `ConnectionStrings__DefaultConnection` 这类环境变量覆盖 `appsettings`。 | `PublishEnvironmentOverrides()` 在容器启动后、访问 `Services` 之前写入连接串 / Hangfire / JWT 等配置，并在 `DisposeAsync` 中还原。 | 解决 `Program.cs` 在服务注册阶段就急切读取配置、晚于 `ConfigureAppConfiguration` 的问题，让测试库地址真正生效。 |
| **测试专用故障控制器** | 仅存在于测试程序集里的控制器，用来稳定触发特定异常。 | `WebApplicationFactory/TestFaultController.cs`：`GET api/v1/__test/fault/unhandled` 抛 `InvalidOperationException`，`GET api/v1/__test/fault/concurrency` 抛 `DbUpdateConcurrencyException`。 | 否则很难在真实管道里稳定制造「未处理异常」和「并发冲突」两种场景来断言 500 / 409 的响应格式。 |
| **xUnit** | .NET 常用测试框架（`[Fact]`、`[Theory]`、`IAsyncLifetime`、`IClassFixture`）。 | 全部 4 个测试项目；`Directory.Packages.props` 中 xunit 2.9.3、xunit.runner.visualstudio 3.1.5。 | 组织测试用例与夹具生命周期。 |
| **FluentAssertions** | 可读的断言库（`.Should().Be(...)`）。 | 集成测试中对状态码、Content-Type、ProblemDetails 字段、筛选结果做断言。 | 断言失败信息清晰，测试本身可读。 |
| **TRX 测试结果文件** | Visual Studio / `dotnet test` 的 XML 格式测试结果（`--logger "trx;..."`）。 | CI 中每个测试项目输出一个 `.trx` 到 `TestResults/`，再由 `actions/upload-artifact` 上传。 | 构建通过与否之外还能下载详细结果排查失败用例。 |

---

## 四、CI 与工程化术语

| 名词 | 一句话定义 | 在本项目中用在哪 | 解决了什么问题 / 起到什么作用 |
|---|---|---|---|
| **GitHub Actions** | GitHub 的托管 CI/CD 服务。 | `.github/workflows/ci.yml`，`on: push / pull_request`。 | 代码托管在 GitHub 后无需自建 CI 机器。 |
| **Workflow / Job / Step** | Workflow 是一个 YAML 文件定义的自动化流程；Job 是一组在同一 runner 上顺序执行的步骤；Step 是单个命令或 Action。 | `ci.yml`：1 个 workflow、1 个 job `build-and-test`（`ubuntu-latest`，超时 30 分钟），步骤依次 checkout → setup-dotnet → restore → build → 4 组测试 → upload-artifact。 | 结构简单、串行依赖清晰：任何一步失败后续步骤不执行，整体标红。 |
| **Runner** | 执行 workflow 的机器（GitHub 托管或自建）。 | `runs-on: ubuntu-latest`；runner 上预装 Docker，可运行 Testcontainers。 | 无本地环境的机器也能跑集成测试，这是本次接入 CI 的关键前提。 |
| **`actions/checkout` / `actions/setup-dotnet`** | 官方 Action：拉取仓库代码；安装指定版本 .NET SDK。 | `dotnet-version: "10.0.x"`。 | 干净环境里自动拿到 .NET 10 SDK。 |
| **`dotnet restore` / `--no-restore` / `-c Release`** | 还原 NuGet 包；后续命令跳过重复还原；以 Release 配置构建。 | CI 先 `dotnet restore SmartTaskManagement.sln`，再 `dotnet build ... --no-restore -c Release`，测试均带 `--no-build -c Release`。 | 还原一次、构建一次、测试复用产物，速度更快且测试的就是发布配置的产物。 |
| **`--logger "trx;LogFileName=..."` / `--results-directory`** | 指定测试结果格式、文件名与输出目录。 | Domain / Application / Infrastructure / API 四个项目各输出一个 `.trx` 到 `TestResults`。 | 保留每个项目的独立结果文件，便于排障与留档。 |
| **Artifact（`actions/upload-artifact`）** | 把 CI 运行中产生的文件打包保存供下载。 | `if: always()`、`name: test-results`、`path: TestResults/*.trx`、`if-no-files-found: ignore`。 | 即使测试失败也能拿到结果文件分析。 |
| **Concurrency（workflow 并发控制）** | 同一分支的新运行可以取消旧的运行。 | `ci.yml` 顶部 `concurrency` 配置。 | 避免连续 push 时旧运行占用 runner 与时间。 |
| **`DOTNET_NOLOGO` / `DOTNET_CLI_TELEMETRY_OPTOUT` / `DOTNET_SKIP_FIRST_TIME_EXPERIENCE`** | 关闭 .NET CLI 欢迎语、遥测与首次运行体验的环境变量。 | workflow 的 `env`。 | 日志更干净、CI 更快、不发送遥测。 |

---

## 五、数据与领域相关（本次集成测试实际覆盖到的名词）

| 名词 | 一句话定义 | 在本项目中用在哪 | 解决了什么问题 / 起到什么作用 |
|---|---|---|---|
| **jsonb** | PostgreSQL 的二进制 JSON 存储类型，支持 `@>` 包含运算与 GIN 索引。 | `WorkItem.Tags` 存为 jsonb；筛选 `tag` 用 `EF.Functions.JsonContains(w.Tags, json)` 翻译成 `tags @> '["urgent"]'`；`WorkItemRepositoryTests` 与 `WorkItemFilteringTests` 覆盖精确匹配、区分大小写、通配符按字面量、租户内生效。 | 一个字段存任意标签数组还能走数据库筛选；集成测试用真库证明 EF 能正确翻译。 |
| **多租户（Tenant）** | 一套程序服务多个相互隔离的组织，数据按租户划分。 | JWT 中的 tenant claim；`TenantMiddleware`；仓储查询带 `TenantId`；集成测试验证跨租户读写被拒绝、标签筛选只在本租户内生效。 | 数据隔离是安全底线；集成测试验证它在真实数据库查询层面成立。 |
| **xmin（系统列并发令牌）** | PostgreSQL 每行隐藏的事务 ID 列，行被更新后自动变化。 | `WorkItem.RowVersion` 映射到 `xmin`，EF 把它当并发令牌。 | 不用手写版本号列就能实现乐观并发；并发修改会抛 `DbUpdateConcurrencyException`，进而被统一映射为 409。 |
| **Hangfire** | .NET 后台任务框架。 | 本机容器与集成测试都使用；测试夹具为它单独建 `Hangfire` 库，使 Respawn 只清应用表。 | 避免后台任务表与业务表混在一起被误清。 |

---

## 六、关于「已验证」与「待补充」

| 项目 | 状态 |
|---|---|
| 本地构建（Debug / Release） | 已实际执行，0 error |
| Domain 54、Application 23、Infrastructure 19、API 37 测试 | 已在本机用 xUnit console runner 运行 Release 产物，全部通过（合计 133） |
| `dotnet test` 命令本身 | 本会话里 testhost 启动被进程权限拒绝（Win32Exception / Access denied），未能完成；不是测试失败。CI 里使用 `dotnet test`。 |
| `/scalar`、`/scalar/`、`/swagger/v1/swagger.json`、`/health` | 已对重建后的容器用 curl 实测，见 README 与 `PROGRESS.md` |
| GitHub Actions 远端运行结果 | **已实际运行并通过**：[run #51794695646](https://github.com/yyr7s/smart-task-management-api/actions/runs/51794695646)（2026-12-25，commit `7303b71`，`success`）。流水线定义见 `.github/workflows/ci.yml`。 |
| dueDate 筛选 | 既有缺陷，本次未改应用代码：非 UTC 主机上 `DateTime.TryParse` 得到 Local/Unspecified，Npgsql 写入 `timestamptz` 时抛异常；集成测试只断言非法值被忽略。修复需改为 `DateTimeStyles.AdjustToUniversal | AssumeUniversal`，留作待办。 |
| priority 排序 | 既有行为，本次未改：按数据库文本字典序（High < Low < Medium），集成测试按现状断言并注明。 |
