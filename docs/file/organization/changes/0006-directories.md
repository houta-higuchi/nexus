# 0006 虚拟目录、文件关联与副本

## 背景

[工单 07](../../../../.scratch/file-management/issues/07-directories.md) 在上传、版本和任务基础上落实 F02、F04。基线 `1213da0` 已合入 06。

## 变更内容和范围

按[领域模型](../domain-model.md)实施父子目录、路径、目录操作、按来源维护关联、分页浏览、文件详情、剪切和独立副本。上传接受并校验目标目录。新增 File 迁移、显式 API、契约及相关测试和文档。

## 不涉及范围

标签模型与选择性复制、目录配置和维护关系、自动归档计算、回收站、历史审计、批量筛选、前端及容量验证按后续工单实施。保持应用准入及上传联调边界。

## 影响分析

在 File 内新增表和约束。契约引用已有 Nexus.Application.Contracts 分页组件。目录写入需防止并发成环，关联写入与最后来源解除需串行。删除只沿目录、关联和来源清理，副本引用当前 Blob。复用 Worker 的 BatchFiles 组处理大型目录删除。无跨业务模块依赖。

## 验收与测试边界

1. Unit Test 通过目录领域规则验证根级、同级精确重名和自身、子孙环，通过文件构造验证同名独立。数据库并发与分页另由 Integration Test 验证。
2. Integration Test 通过 File API 和隔离 PostgreSQL 上的来源仓储公开接口验证手动加两条规则、重复与并发增删、最后解除、去重和未归档分页。规则计算在 09 验证。
3. Integration Test 通过登录后的 API 验证上传与修正、剪切、复制后独立 V1 和元数据、目录删除后历史下载。副本默认不带标签由全新文件与空标签修订验证，带真实标签的选择性复制依赖 08。
4. Build Verification 和 Static Analysis 检查解决方案、架构规则、迁移、OpenAPI、文档路径及链接。未涵盖容量实测。

## 部署与回退

使用 PostgreSQL 15 或以上版本，验证环境为 16。备份 File 库后用 [DbMigrator](../../../../aspnet-core/services/src/Nexus.DbMigrator/README.md) 执行 file 迁移。VirtualDirectories 新建目录表，DirectorySources 新建关联和来源表。部署同版 [API](../../../../aspnet-core/services/src/Nexus.File.HttpApi.Host/README.md) 和启用 BatchFiles 的 [Worker](../../../../aspnet-core/services/src/Nexus.File.Worker/README.md)。本组用 FileId 记录目录 ID，Progress 标识 DeleteDirectory。回退前停写，排空删除任务和带目录的上传，另存目录及来源数据。回退至 FileTaskLeases 会删除这三张表，不删除文件或版本。

## 实施结果

[管理契约](../openapi.yaml) 覆盖 12 个操作。目录树按父链递归查询，目录、文件和来源在数据库端分页。来源变更在事务内锁文件行，移除最后来源后删除关联行。上传目标在创建、修正和最终提交时检查，提交失败后可改目标并复用内容。副本使用当前内容引用、独立文件 ID 和 V1，保留文件名、描述和扩展属性，创建者取当前会话。剪切只移动手动来源。

大型目录的分界值在设计中未指定。为控制同步事务，本单采用目录和关联合计 500 条，超过后按每批最多 500 条处理。501 个子目录样本通过，未推断大规模吞吐。补测发现排队期间可写入即将删除的目录，增加父链检查，拒绝此时新建子目录、指定上传目标或写入关联。

构建零警告、零错误。架构 154 项、File 56 项均通过，无跳过。最后增加删除排队保护后重新构建，架构 154 项、受影响的目录集成测试 6 项通过。EF 工具 10.0.6 提示低于运行时 10.0.11，无模型差异。两份 OpenAPI 解析无错误或警告，管理路由与显式控制器一致。命令、测试边界与结果见[工单](../../../../.scratch/file-management/issues/07-directories.md)。
