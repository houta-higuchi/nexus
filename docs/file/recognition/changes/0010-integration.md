# 0010 文件智能识别与治理隔离集成验证

## 变更背景

[父工单 #300](https://github.com/houta-higuchi/nexus/issues/300) 的[五阶段路线图](../tasks.md)尚未完整交付。主工作树 `main` 基线为 `8830a4e0`，本地 `file-recognition` 分支以 `a6b771c0` 纳入设计与工单索引，在 `7e678626` 汇合六项隔离实现与总审修复。按 [Q64](../requirements.md) 后续确认，本批只在现有 File 六层内使用 PostgreSQL 隔离库和合成样本。

## 变更内容与范围

汇总各项合并、审查及复验依据，更新 File 入口、术语和识别现行文档，核对集成差异中的文档与契约。工单及依赖以 [GitHub #300](https://github.com/houta-higuchi/nexus/issues/300) 和各子工单为准。

## 不涉及范围

不修改代码、历史记录或 ADR，不另建规格或工单副本。不合入主线、推送、迁移共享库或部署。不接入企业资料、AI、业务查询或生产授权，不开放对外识别入口、真实方案发布、自动落标或回填。

## 影响分析

[既有入口](0004-scoped-tags.md#既有入口与授权影响)沿用原授权。上传、检索、索引和归档仍按无范围标签处理，旧客户端全量编辑保留范围关联。执行批量移除时，撤回受保护关联须有当前委派和逐文件许可。合并先返回规则冲突，无法核验委派时禁止转移受保护关联。详见[组织管理契约](../../organization/openapi.yaml)。

本批仅在本地服务或测试宿主模拟[独立授权](../authorization.md)，现有应用准入和四项文件用途均不扩权。没有新增跨模块依赖、页面、HTTP 路由、任务、授权清单、执行器或网关配置。五项迁移仅在隔离库演练，范围唯一索引与旧写入不兼容，不能混跑新旧节点。共享环境升级仍需单独评审、停写、备份并排空相关合并任务。

## 最终实施结果

### 合并与验收边界

[#309](https://github.com/houta-higuchi/nexus/issues/309) 的新增授权与契约、[#344](https://github.com/houta-higuchi/nexus/issues/344) 的业务查询仍待评审。沿 GitHub 上的 [68 条直接前置](0002-github-issues.md)逐级核对，两项评审共阻塞 40 张下游工单，同时依赖两者的只计一次。其余六项仅实施下列隔离范围，均未完成整单验收。表内提交为本地合并节点。

| 工单及专项记录 | 合并 | 隔离验证覆盖 | 仍未开放或未验证 |
| --- | --- | --- | --- |
| [#310 存量来源](0003-legacy-sources.md) | `f6943ff4` | 逐关联迁移与重跑、撤回留痕、越权拒绝、旧读写兼容 | 真实来源展示与许可、受保护关联的合并委派 |
| [#311 范围标签](0004-scoped-tags.md) | `0508564d` | 同码分离、按获准配对精确查询、分层冲突和旧值保留 | 真实范围来源、扫码入口和范围目录写入 |
| [#312 标签定义](0005-tag-profiles.md) | `c6ca8451` | 默认关闭、格式与保存校验、改名重开、并发和撤权 | 管理员页面及真实逐字段授权 |
| [#313 文件名草稿](0006-scheme-drafts.md) | `926ec44e` | 简单与高级规则、修订冲突、合成文件名预览与拒绝原因 | 管理页面与真实草稿读写、预览许可 |
| [#314 方案版本](0007-scheme-versions.md) | `587ee4bb` | 合成试运行、不可变版本、切换与回退、材料过期和风险限制 | 真实发布、高风险质量依据及正式生效 |
| [#354 归档预演](0008-archive-simulation.md) | `554992bd` | 固定清单的目录与来源差异、输入重验、不写库、不发通知 | 真实清单、知识库影响、审批和执行 |

### 集成审查

[总审修复](0009-integration-review.md) `346dcb90` 已通过 `7e678626` 合入集成分支。

- **行为与授权**　恢复合并冲突的返回顺序，拒绝空样本预演，保留每项拒绝原因。等待锁后重新核验试运行材料期限，各版本操作只核验涉及的目标。对应回归均通过。合并、预演和混合拒绝三组最初失败日志被复测覆盖，首次结果仅见 0009。
- **代码与架构**　目标资格和快照比较归领域层，应用层按操作核验许可，分离试运行输入，复用受限字段投影和审计。修正查询与映射命名空间后架构测试通过。

### 集成复验（7e678626）

使用 .NET SDK 10.0.107、Docker 20.10.14 和 Node 24.19.0。提前还原 .NET 依赖，在 `nodejs/` 用 `pnpm --filter @nexus/file-access build` 构建网关联调依赖，再到 `aspnet-core/` 执行。以下省略日志参数，TRX 仅保留在本机。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
dotnet build Nexus.slnx --no-restore -m:1
for suite in Domain Application EntityFrameworkCore; do
  dotnet test "modules/file/test/Nexus.File.$suite.Tests" --no-build -m:1
done
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 \
  --filter 'FullyQualifiedName~Recognition.|FullyQualifiedName~Tags.|FullyQualifiedName~Archives.|FullyQualifiedName~SearchTests|FullyQualifiedName~MergeBatchTests|FullyQualifiedName~Bootstrap.MigrationTests|FullyQualifiedName~ExplorerTests|FullyQualifiedName~DirectoryTests|FullyQualifiedName~RecycleTests|FullyQualifiedName~WorkerTests'
NEXUS_NODE_FILE_ACCESS=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 \
  --filter 'FullyQualifiedName~Gateway.FileMigrationTests'
```

- Build Verification　Debug 全解构建通过，零警告、零错误。
- Unit Test　领域 49 项、应用 8 项通过。
- Static Analysis　EF 模型一致性 1 项、架构 183 项通过。
- Integration Test　首轮 File 专项 93/95、IAM 网关既有 File 迁移 5/6 通过，含 Node 机器身份用例。

首轮 File 与其他工程并行执行，339/342 通过，3 项失败，无跳过。

| 失败用例 | 首轮现象 |
| --- | --- |
| Gateway · Legacy_site | Testcontainers 初始化时回收容器报 DockerContainerNotFoundException，未进入路由断言 |
| File · Simple_edit | 草稿用例初始化迁移时 PostgreSQL 连接失败，Npgsql 发出 SSLRequest 后收到 H |
| File · Renewed_grant | 观察阻塞关系 20 秒超时，未到达材料过期断言。锁等待的观察方式不稳定，另由后续变更修正 |

保持代码和筛选条件不变，按原命令先后整组重跑 IAM 网关（6/6）和 File（95/95）。两组 TRX 的用例 ID 均与首轮一致，Node 用例两轮均通过。以 GatewayRetry、FileIntegrationRetry 和其他四组 TRX 计，**342/342 通过，零跳过**。未累加重复执行。另在独立工作树复现了锁观察问题，首轮未留存数据库会话，无法确认当次时序。上述结果仅覆盖本次隔离专项，既有网关回归不能证明新增识别授权已接入。

Static Analysis 对比 `8830a4e0`，36 份 Markdown 的 566 个本地链接（含 15 个锚点）、48 张子工单索引、目录、图源 JSON 和 Git 空白检查通过。识别与组织管理两份 OpenAPI 3.0.3 YAML 解析通过，分别核对 112 和 189 个内部引用，操作 ID 无重复。
