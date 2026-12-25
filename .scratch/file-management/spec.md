Status: ready-for-agent
Blocked by: None

# File 文件管理与传输实施规格

[业务范围 F01～F08](../../docs/file/README.md) · [共享术语](../../docs/file/GLOSSARY.md) · [模块架构](../../docs/file/architecture.md) · [验收场景](../../docs/file/upload/design.md) · [传输契约](../../docs/file/upload/openapi.yaml) · [管理契约](../../docs/file/organization/openapi.yaml) · [预览契约](../../docs/file/explorer/openapi.yaml) · [五阶段验收](../../docs/file/organization/changes/0011-capacity.md)

## 目标与边界

企业用户通过虚拟目录、条码和工单查找同一份生产报告。上位机可以发送一次普通 HTTP 请求，也可以在大文件中断后继续上传。上传只需等待文件版本可靠保存和归档任务登记，历史数据归档不得阻塞新的上传请求。

各项实施和实测结果见对应工单。文件权限、工厂网关及应急策略、外部分享、正文全文检索、秒传、存储迁移管理及客户端直传均不在本期范围。沿用现有应用登录和准入，免鉴权仅限上传联调。

## 已确认的交付规则

- 文件按 ID 标识。普通上传与分片上传共用会话和版本逻辑。新文件与追加版本由 fileId 区分。版本冲突或提交失败后复用已上传内容。
- 大小一律使用字节。默认分片 8 MiB，上限 10 GiB，序号从 1 开始。取消或过期后更换 requestId。初始请求快照与可修正元数据分开保存。
- 会话锁定存储实例。默认实例不可写时拒绝新上传，即使另一个实例可用也不自动切换。相同物理内容可共享，清理前以实际版本引用为准。
- 目录配置含根目录与有序一级标签数组。普通标签需要匹配，分类标签仅用子标签值生成路径。批量重算用双修订号防止过期写入，按文件短事务替换来源。
- API 和 Worker 分别装配。PostgreSQL 持久化任务，单实例分组并发。Nacos 按宿主读取启动配置。Framework 只提供调度基础能力。
- 管理契约覆盖目录、文件检索、标签、归档、批量任务、回收站和操作历史。传输契约已覆盖八项上传与两项下载操作，并覆盖历史版本恢复和存储管理，范围下载响应、会话结果、空响应及默认存储不可写的约定已确认，见[上传设计](../../docs/file/upload/design.md)。取消或过期记录默认保留 30 天且可配置，见[工单 04](../../docs/file/upload/changes/0012-request-recovery.md)。预览首批验收 PDF、图片和 Office，验证同名文件和不同版本的缓存隔离，见[预览设计](../../docs/file/explorer/design.md)与[预览契约](../../docs/file/explorer/openapi.yaml)。不把契约示例当作新增的业务要求。

## 执行与验证

按以下五个阶段推进。表中编号指向独立工单，前置条件以各工单的 Blocked by 为准。仅 01 无前置。复用[后端验证说明](../../aspnet-core/docs/testing.md)和[前端运行说明](../../apps/README.md)，遵守[仓库变更规范](../../AGENTS.md)。实施前在受影响功能的 changes 目录登记实施变更，设计记录不能充当已完成的实施记录。

每项验收使用 Unit Test、Integration Test、Static Analysis 或 Build Verification。验收条件未满足时保留未勾选状态。缺少工程记为 BLOCKED。工单完成后在 Comments 追加实际验证命令、结果和差异，并回填对应实施记录。[工单 20](issues/20-capacity.md) 分列设计基准、实测结果和未覆盖项。

大文件实传验收使用 1 GiB（1,073,741,824 字节），默认 8 MiB 分为 128 片。产品上限仍为 10 GiB。用长度和分片计算的 Unit Test 验证 1,280 片及超限一字节的边界，不生成或传输 10 GiB 文件。其他容量指标保持不变。见[验收范围变更](../../docs/file/upload/changes/0009-large-file-acceptance.md)。

## 工单与覆盖范围

下表中的“场景”对应[传输设计末尾的联调清单](../../docs/file/upload/design.md)。其余任务按 F 编号和工单中的验收条件检查。

### 阶段 1　磁盘传输

| 工单 | 前置 | 需求 | 联调场景 |
| --- | --- | --- | --- |
| [01 建立 File 模块、宿主和独立迁移](issues/01-foundation.md) | None | F01 F03 | — |
| [02 磁盘普通上传与初始文件版本](issues/02-disk-upload.md) | 01 | F01 F02 F03 | 1 |
| [03 分片续传、完整性与上传大小边界](issues/03-resumable.md) | 02 | F01 | 2 4 12 21 |
| [04 请求幂等、会话找回与元数据修正](issues/04-request-recovery.md) | 03 | F01 F02 | 3 7 8 11 22 23 |
| [05 追加版本、历史恢复与范围下载](issues/05-versions-download.md) | 04 | F01 F02 F03 | 14 16 17 19 |

### 阶段 2　后台任务和归档

| 工单 | 前置 | 需求 | 联调场景 |
| --- | --- | --- | --- |
| [06 持久化任务、分组调度与租约恢复](issues/06-worker.md) | 05 | F01 F07 | 9 13 18 |
| [07 虚拟目录树、文件关联和独立副本](issues/07-directories.md) | 06 | F02 F04 | — |
| [08 两级标签、生命周期与上传校验](issues/08-tags.md) | 07 | F01 F05 | 6 14 |
| [09 目录配置与按文件增量归档](issues/09-archive.md) | 08 | F04 F05 F07 | 9 18 |
| [10 普通标签合并与批量任务控制](issues/10-merge-batch.md) | 09 | F04 F05 F07 | — |

### 阶段 3　存储与清理

| 工单 | 前置 | 需求 | 联调场景 |
| --- | --- | --- | --- |
| [11 S3 存储与传输契约复用](issues/11-s3.md) | 10 | F01 F02 F03 | 2 4 7 12 16 17 19 |
| [12 多存储实例、平滑只读与统计](issues/12-storage-lifecycle.md) | 11 | F03 | 20 24 |
| [13 共享内容、回收站及历史保留](issues/13-dedup-recycle.md) | 12 | F02 F03 F08 | 5 10 11 22 |

### 阶段 4　管理端与预览

| 工单 | 前置 | 需求 | 联调场景 |
| --- | --- | --- | --- |
| [14 资源管理器、目录浏览和文件详情](issues/14-explorer.md) | 13 | F02 F04 F06 | — |
| [15 扫码、标签组合和批量文件操作](issues/15-search.md) | 14 | F04 F05 F06 | — |
| [16 文件夹上传与传输列表](issues/16-transfer-ui.md) | 14 | F01 F02 F06 | 8 14 15 19 23 |
| [17 kkFileView 预览与图片缩略图](issues/17-preview.md) | 14 | F06 | — |
| [18 归档、存储和任务管理页面](issues/18-backoffice.md) | 15 16 17 | F03 F05 F06 F07 F08 | — |

### 阶段 5　全链路验证

| 工单 | 前置 | 需求 | 联调场景 |
| --- | --- | --- | --- |
| [19 双存储、多实例与故障恢复回归](issues/19-resilience.md) | 18 | F01 F02 F03 F04 F05 F06 F07 F08 | 1～24 |
| [20 容量验证与五阶段验收汇总](issues/20-capacity.md) | 19 | F01 F02 F03 F04 F05 F06 F07 F08 | 18 21 |
