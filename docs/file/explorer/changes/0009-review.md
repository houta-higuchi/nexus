# 0009 File 集成评审修复

## 背景、变更内容与范围

工单 01～20 集成后，按 0549edd 规格与规范评审复核并修正 File 应用准入、错误消息、前端预览、表单、标签与回收站分页。功能级变更，对应[当前设计](../design.md)。

## 影响分析与不涉及范围

沿用 File 模块、PostgreSQL、已有 Worker 和两种存储适配器。兼容既有 HTTP 调用，涉及持久化时新增迁移。无跨模块生产依赖。File.Domain.Shared 通过现有框架 Nexus.Domain.Shared 的 ErrorMessages 注册资源。不涉及权限体系重设、生产部署、历史迁移改写或再次全量造数。

## 测试边界

按既定 Unit Test、Integration Test、Static Analysis 和 Build Verification 逐项回归。编号对应规格、S 对应规范、J 对应建议。

- S1 直接调用应用契约及登录网关，覆盖拒绝、准入及专用入口，不扩展到文件级授权。
- S7 HTTP 和异步任务、浏览器，覆盖中文消息与错误码，不增加多语言页面。
- 5、S10、S11、J2、J3 File Admin 请求和真实组件，覆盖 MIME、401、表单命名、标签解析与分页，不含全浏览器矩阵。

## 实施结果

| 事项 | 实施与验证 |
| --- | --- |
| S1 | 会话过滤器在 File 准入复核成功后写入声明，10 个应用服务统一复核签发方与用户。Direct_access 验证只有登录、来源不符或用户不符均拒绝，匹配声明允许访问。匿名测试上传和专用预览回源仍走各自入口。 |
| S7 | 注册中文消息资源，响应保留 code。Management_protects 和 Concurrent_appends 验证重名、停用、版本冲突。静态比对 39 个完整错误码及前后端消息映射。传输队列用中文提示同步失租并等待手动重试。 |
| 5、S10 | 分片会话提交浏览器提供的 MIME，预览与普通 API 复用 401 跳转。浏览器验证携带原页面地址重新登录，保护预览的媒体类型和错误分类。 |
| S11、J2、J3 | 修正 23 处表单、弹窗与实例命名，静态复查无遗漏。上传和批量操作共用标签解析，保留子标签空白与分隔符。回收站使用 useFileGrid，保留总数、当前页选取与全部匹配恢复。 |

File Admin 在应用根目录执行 corepack pnpm typecheck、corepack pnpm test、corepack pnpm build，类型检查和生产构建通过，测试 44/44。按[隔离预览说明](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#版本预览与图片缩略图)使用 kkFileView、LibreOffice 和浏览器执行 Isolated_renderer，PNG、PDF、DOCX、同名与不同版本均通过，转换进程正常退出。

### 验证汇总

2026-12-25，按[真实站点说明](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md#传输进程中断与真实站点)构建三个前端站点，启用 NEXUS_BROWSER=1，在 Nexus.Iam.IntegrationTests 按 FileTransferTests、FileSsoTests、BootstrapTests、ArchitectureTests 筛选，8/8 通过。另用 Fixtures/run-s3.sh browser 验证真实登录后 S3 文件夹恢复，1/1 通过。后端单测、构建与架构见[组织管理记录](../../organization/changes/0012-review.md)。

静态检查覆盖最新功能文档、三份实施记录、工单和相关工程说明，本地链接和锚点可解析。三份 OpenAPI 共 60 个不同的 operationId、298 处内部引用。新增输入保留原 HTTP 路由。已检查 git diff --check 和暂存区空白。
