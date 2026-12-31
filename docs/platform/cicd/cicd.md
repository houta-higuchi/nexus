# 从 Git 提交到可回退的发布

[方案入口](requirements.md) · [可编辑流水线图](../../excalidraw/cicd-release.excalidraw) · [迁移与回退](backup-recovery.md)

目标是让一次合并到 staging 的变更只更新受影响组件，且能确切回答线上每个组件来自哪个提交。[本地全仓部署计划](../../../deploy/README.md)可核对当前检出。仓库已配置合并验证和 Actions 制品交付。托管验证、正式签发、发布和回退仍待验收，见[GitHub 工单进度](https://github.com/houta-higuchi/nexus/issues/16)。

## 触发与权限

| 入口 | 做什么 | 允许的写操作 |
| --- | --- | --- |
| ci.yml | 开发分支和 PR 运行验证。PR 实际合并到 staging 后核对合并提交，非纯文档变更验证通过才上传候选包 | 验证作业只写报告、缓存和候选制品，合并发布作业使用独立的受限身份，外部 PR 不授予部署密钥 |
| release.yml（规划） | 验证通过的 staging 提交生成不可变制品和完整发布清单 | 限本仓库制品与发布记录 |
| deploy.yml（规划） | 自动部署 staging 或手动选择成功版本 | 受限环境通过 SSH 请求固定命令 |
| rollback.yml | 选择历史兼容版本并重新验证 | 复用部署锁和清单，禁止直接还原数据 |
| bootstrap.yml | 选择已登记主机和版本，一次触发软件自动安装与首次全量部署 | 短期安装权限用后撤回，后续发布阶段使用独立受限身份 |
| scheduled-tests.yml | 定期与按需专项回归和证书检查 | 只写报告、故障通知，隔离测试数据 |

复用 build-dotnet.yml、build-frontend.yml，Node.js 后端合入后增加 build-nodejs.yml。工作流依赖固定到审核过的提交，权限按作业设置。构建作业不持有云端业务密钥。仅对受信 staging 的确切提交签发发布清单。环境级串行部署，CI 可取消过期构建，已开始迁移的发布不得被新推送中断。

当前采用[公开仓库交付流程](../../../deploy/README.md)，制品经 Actions 分发。ci.yml 中的 deploy 作业只在合并到 staging 后访问同名受限环境，向 B 发送已签名的候选制品，核对运行版本。数据库变更会暂停。

## 在 Monorepo 中选择组件

对照受信提交中的项目入口和组件清单，先确定全仓范围，再分析差异。记录各项目的独立制品、随宿主交付关系、按需任务或仅验证用途。首次全量部署，增量发布也要核对所有项目的实际归属和结果。新增未登记工程、缺少目标实例或未能说明已删除项目的去向时阻断发布。禁止自动删除持久数据。

1. CI 以 PR 合并基点或推送前提交为基线。CD 用**目标环境最后一次成功发布所覆盖的源版本**与候选版本比较，处理上次失败、跳过发布和回退。单组件操作按组件源版本比较，不能将未部署的变更标为完成。
2. 识别新增、删除、重命名两端和共享输入。对 .NET 项目引用、ABP 装配、公开契约、测试及部署模板建立反向依赖闭包。基线缺失、未知依赖、图解析失败或旧制品缺失时全量验证和重建。
3. 解析出测试、制品和重启三份列表。依赖输出未变的组件沿用原摘要。部署锁内重新比较当前成功清单，发现版本变化则重算。自动任务跳过过期提交，手动回退有显式目标和原因。

| 示例输入 | 必须覆盖 |
| --- | --- |
| apps/iam-admin 页面 | IAM 静态制品、对应站点测试。登录流程变更增加三站联调 |
| apps/sso 或登录契约 | 三站登录、免登与退出。契约变更验证前后端组合 |
| WebGateway 或 BFF | 共用网关镜像、两个站点实例及真实网关测试 |
| IAM、File、Framework | 从引用图找全部宿主、测试和迁移项目。仓库级 SDK、集中包和构建规则变化全量检查 .NET |
| File Worker 独有代码 | Worker 镜像、任务和接管测试。共享上传策略变化同时验证 API |
| Nacos 文档、部署模板 | 配置校验、差异、目标服务重启或部署工具测试。无源码变化可复用镜像 |
| 仅说明文档 | 链接与目录检查，不发布。作为生成输入的契约或脚本不能按文档忽略 |

## 验证与成本

以下为托管 CI 和受信发布的验证要求。开发笔记本按受影响功能运行构建和测试，无需模拟完整链路。首次安装与部署验收见[已购双机部署步骤](deployment.md)。

- [前端](../../../apps/README.md)在三个应用根目录分别使用 Node 24、pnpm 10.33.4，执行 `corepack pnpm install --frozen-lockfile`、`corepack pnpm typecheck` 和 `corepack pnpm build`。两个 Admin 检查 Vben stub 并运行 Chrome 的 `corepack pnpm test`。SSO 由真实登录集成测试覆盖。
- [.NET 验证](../../../aspnet-core/docs/testing.md)在 aspnet-core 下按 global.json 安装 .NET 10。依次还原、Release 构建 Nexus.slnx，执行架构检查、受影响单元和隔离集成测试。发布用相同配置的 dotnet publish。保留 Worker 的 Linux 原生库并实际生成缩略图。
- staging 放行前汇合三个 dist、Chrome、开发证书、Docker 和所需临时依赖。按[IAM 测试说明](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)启用 `NEXUS_BROWSER=1`。从临时 TRX 提取必测列表、测试数量、跳过原因和失败位置。若 I/O 异常链明确包含端口占用，报告增加 `cause=AddressAlreadyInUse`。只保留固定原因代码和脱敏摘要。必测缺项、跳过、失败均阻止发布。
- [大文件、S3 与进程恢复](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md)用独立依赖矩阵，定期或手动运行，相关改动时提升为发布前必测。主机空间不足则分作业并顺序执行重型场景。真实 kkFileView 预览由[独立测试](../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/README.md)验证。
- 监测平台变更跑独立平台测试。失败时在报告 `monitoring.failures` 中记录可识别的用例名、异常类别、测试源码位置和 HTTP 错误状态码。回放子进程失败时标明 IAM 或 Agent，切换用例另记录调用行。若日志包含关联测试的 .NET 堆栈，`monitoring.correlationLines` 汇总该阶段出现的 CorrelationTests.cs 行号。报告不输出命令参数、异常消息和原始日志。
- 缓存按系统、工具链和锁文件隔离，受信作业不执行不可信 PR 产物。测试报告短期保留，版本清单长期保留。按[Actions 计费](https://docs.github.com/en/billing/concepts/product-billing/github-actions)和[Packages 计费](https://docs.github.com/en/billing/concepts/product-billing/github-packages)跟踪每月消耗，耗尽免费额度时通知并暂停收费任务。

## 版本清单和制品传输

| 字段 | 用途 |
| --- | --- |
| releaseId、source、previous、createdAt | 唯一版本、完整 Git SHA、上次成功版本、UTC 时间。日期加流水号便于查阅 |
| components | 每个组件的源 SHA、镜像 digest 或静态归档 SHA-256、平台、构建运行 ID。两个 Gateway 共用镜像 |
| config、inventory | 模板和节点清单版本、每个 Data ID 的实际内容摘要、密钥版本引用。敏感值不入清单 |
| migrations、compatibility | 两库起止版本、目标版本验证和恢复证据、成组更新要求。回退旧应用时另核对兼容性 |
| evidence | 测试报告、签名验证、实际部署节点、激活与回退结论。运行结果独立追加，不覆写原清单 |

前端按应用独立制作只含 dist 的归档，后端六种镜像包括一次性 DbMigrator。GHCR 存储版本化镜像和 OCI 静态制品。提交标签供检索，部署固定摘要。对签名清单与下载内容逐项验签、验摘要。服务器使用只读拉取身份。

大陆网络先测 GHCR 及基础镜像可达性。失败时由受信 Runner 导出**同一批** OCI 制品与签名清单，通过受限传输目录分批送达，核对传输摘要和 OCI 描述符再导入。两条路径均失败则保持旧版在线。禁止临时拉取 latest 或在业务机重新构建。

保留最近五个成功清单所引用的全部制品和配置，额外保护当前、回退和在途版本。清理按引用计数执行。失败报告脱敏后保留，邮件只含版本、阶段与排查入口。
