# Nexus 文件模块

**[五阶段验收汇总](organization/changes/0011-capacity.md)涵盖 F01～F08、传输场景和容量验证。** 从[实施规格与工单索引](../../.scratch/file-management/spec.md)查看依赖及验收条件。[工单 01](upload/changes/0008-foundation.md) 建立 File 后端工程、API 和 Worker 启动入口、独立迁移。[工单 02](upload/changes/0010-disk-upload.md) 接入磁盘普通上传、初始版本与归档登记。[工单 03](upload/changes/0011-resumable.md) 接入磁盘分片续传和上传大小边界。[工单 04](upload/changes/0012-request-recovery.md) 接入请求找回、元数据修正和失败重试。[工单 05](upload/changes/0013-versions-download.md) 接入追加版本、历史恢复和磁盘范围下载。[工单 06](upload/changes/0014-worker.md) 接入七组调度、任务租约与分片异步完成。[工单 07](organization/changes/0006-directories.md) 接入虚拟目录、上传目标、手动来源、剪切与独立副本。[工单 08](organization/changes/0007-tags.md) 接入两级标签管理、文件标签修订、上传校验及指定标签复制。[工单 09](organization/changes/0008-archive.md) 接入目录配置、单文件归档、历史回填、异常和维护关系。[工单 10](organization/changes/0009-merge-batch.md) 接入普通标签合并、批量文件操作和任务控制。[工单 11](upload/changes/0015-s3.md) 接入 S3 兼容存储，复用上传、续传和下载接口。[工单 12](upload/changes/0016-storage.md) 接入多存储配置、平滑只读和实例统计。[工单 13](organization/changes/0010-retention.md) 接入回收站、业务历史和 Worker 清理。[工单 14](explorer/changes/0004-explorer.md) 接入文件资源管理器、版本和回收站页面。[工单 15](explorer/changes/0005-search.md) 接入扫码搜索、组合筛选及批量操作。[工单 16](explorer/changes/0006-transfers.md) 接入文件夹上传、断点恢复及传输列表。[工单 17](explorer/changes/0007-preview.md) 接入 kkFileView 与图片缩略图。[工单 18](explorer/changes/0008-backoffice.md) 接入归档、存储及任务管理。[工单 19](upload/changes/0017-resilience.md) 回归两种存储、跨实例接管和 24 个场景。[工单 20](organization/changes/0011-capacity.md) 记录规模、恢复与性能。

## 设计入口

[文件智能识别与治理](recognition/README.md)已在本地集成存量标签来源保护、方案试运行和只读归档预演等能力，详见[隔离验证范围](recognition/changes/0010-integration.md)。当前上传契约不变，上传后识别、自动落标和 AI 探索均未启用。

| 需要了解的内容 | 文档 |
| --- | --- |
| 首次部署、升级、验证与回退 | [文件管理部署指南](upload/deployment.md) |
| 文件、版本、目录关联与规则修订号 | [共享术语](GLOSSARY.md) |
| 项目依赖、宿主、存储适配器与任务调度 | [技术架构](architecture.md) |
| 标签、虚拟目录、增量归档、删除与恢复 | [目录与归档](organization/design.md) |
| PostgreSQL 数据库边界、主键、唯一约束、引用与并发 | [领域模型](organization/domain-model.md) |
| 上传协议、下载、存储状态和联调场景 | [文件传输设计](upload/design.md) |
| 标签、目录配置、异常、目录和文件列表、来源、剪切与复制 | [管理 OpenAPI YAML](organization/openapi.yaml) |
| 八项上传操作、两项下载操作、历史恢复和存储管理 | [传输 OpenAPI YAML](upload/openapi.yaml) |
| 版本预览与缩略图 | [预览 OpenAPI YAML](explorer/openapi.yaml) |
| 本人私有附件与受控统计清单 | [隔离配置](authorization/assistant-scopes.md) · [内部 OpenAPI](authorization/assistant-scopes.yaml) |
| 指定版本角色许可与四种用途资格 | [隔离部署](authorization/version-grants.md) · [许可 OpenAPI YAML](authorization/version-grants.draft.yaml) |
| 文件资源管理器、传输列表、预览、搜索和任务管理 | [File Admin 设计](explorer/design.md) |
| 实测记录 | [双存储与进程故障](upload/changes/0017-resilience.md) · [容量与验收](organization/changes/0011-capacity.md) |

## 本期需求与验收目标

以工厂上传检测报告为例。上位机联调时通过 HTTP 提交文件、普通标签「生产文件」和子标签「条码 12345678」。文件和版本保存成功且归档任务已登记后，上传即可返回成功。后台依据根目录 `/企业A/文件` 和规则 `[生产文件, 条码]`，将文件关联到 `/企业A/文件/生产文件/12345678`。用户可以从目录进入，也可以直接扫码搜索同一份报告。

| 编号 | 能力 | 可观察结果 |
| --- | --- | --- |
| F01 | 上传与恢复 | 普通上传一次提交。分片可乱序、重复、断点续传。已合并内容在业务提交失败后可重用 |
| F02 | 文件与版本 | 同名独立上传创建不同文件。指定文件和基础版本时追加版本，冲突修正后无需重传。恢复历史版本会生成新版本 |
| F03 | 存储与下载 | 磁盘和 S3 使用相同传输入口。切换默认实例不影响既有会话。范围续传不得拼接不同版本 |
| F04 | 虚拟目录 | 单个文件可在多个目录中出现。「全部文件」按文件 ID 去重。移除一个来源不破坏其他来源 |
| F05 | 标签与归档 | 支持两级标签、有序路径、多值冲突记录、规则启停与增量重算。任务中断后可以继续，旧计算不能覆盖新结果 |
| F06 | 文件管理 | 支持文件夹上传、快捷导航、扫码、组合筛选、批量操作、历史记录及回收站。关闭 kkFileView 后仍可管理文件 |
| F07 | 任务管理 | 支持分组调度、查看进度、分类重试、暂停与恢复。取消任务保留已提交批次 |
| F08 | 清理 | 回收站内的历史版本保留引用。共享内容失去全部引用并经过等待期后才能回收。历史记录独立保留 |

规模以[目录设计中的基准](organization/design.md)为目标，包括千万级文件和单次五百万文件重算。[容量验证](organization/changes/0011-capacity.md)单独记录实测负载与环境。1 GiB 为实传样本，10 GiB 仅验证大小和分片边界。

## 本期边界

[文件权限](authorization/changes/0002-defer.md)不在本次讨论、实现和验收范围内。现有登录与应用准入保持不变，免鉴权只用于测试环境上传联调。通用工厂网关及应急机制另行设计。首期不包含外部分享、全文检索、秒传、对象存储直传和存储迁移管理。

OpenAPI 目前覆盖文件传输、存储管理、目录、标签、归档、回收站、操作历史、批量操作、任务管理、预览和缩略图。物理映射、迁移及适用版本见[数据访问说明](../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/README.md)。

## 五阶段实施顺序

测试采用仓库规定的四类验证，进度以工单中的勾选和验证记录为准。

| 阶段 | 交付范围 | 自动化验证重点 |
| --- | --- | --- |
| 1. 打通磁盘上传 | 建立模块、宿主、独立数据库迁移和磁盘适配器，跑通新文件、分片恢复、版本与范围下载 | Build Verification 验证装配，Static Analysis 检查项目引用，Integration Test 验证 F01～F03 及重复提交 |
| 2. 后台任务和归档 | 建立持久化任务、租约、规则、目录关联和标签合并 | Unit Test 覆盖匹配和修订号，Integration Test 验证 F04、F05、F07，包含重启和并发接管 |
| 3. 存储与清理 | 接入 S3、实例状态、共享内容回收、回收站与历史保留 | Integration Test 在磁盘和 S3 复用传输用例，验证 F03、F08 与故障恢复 |
| 4. 管理端与预览 | 接入四组菜单、资源管理器、传输和任务列表、kkFileView 与图片缩略图 | Static Analysis 和 Build Verification 检查前端，Integration Test 验证 F06、F07 和预览服务不可用时的行为 |
| 5. 全链路验证 | 跨实例传输、并发归档、批量取消和容量验证 | Integration Test 记录实际数据量、资源消耗、进度恢复和操作结果，结合构建与架构检查回归 F01～F08 |

后端验证按[.NET 规范](../../aspnet-core/AGENTS.md)和[测试指南](../../aspnet-core/docs/testing.md)执行，前端验证按[应用说明](../../apps/README.md)在 File Admin 根目录执行。
