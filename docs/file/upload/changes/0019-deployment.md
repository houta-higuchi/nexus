# 0019 文件管理部署与交付

## 变更背景

文件管理 20 张工单及集成评审已落地。部署步骤分散在迁移宿主、API、Worker、存储和站点说明中，需统一首次部署、升级、验收与恢复顺序。

## 变更内容和范围

新增[部署指南](../deployment.md)，从[模块入口](../../README.md)链接，并校正 File API 启动说明中过时的任务状态。覆盖 File 数据库、共享存储、认证与站点对接、可选预览和运行检查。

## 不涉及范围

不修改业务、测试、迁移、历史记录或架构决策。不执行共享数据库变更、线上部署、远端推送或其他功能环境清理。

## 影响分析

仅更新文档，无新依赖。明确 File 专用迁移参数、数据与存储配套备份、凭据保护和旧客户端升级注意事项，避免误运行 IAM 初始化或回滚后丢失文件引用。

## 最终实施结果

已补齐部署与恢复步骤，修正 API 说明中的归档和清理状态。核对 [API](../../../../aspnet-core/services/src/Nexus.File.HttpApi.Host/README.md)、[Worker](../../../../aspnet-core/services/src/Nexus.File.Worker/README.md)、[迁移入口](../../../../aspnet-core/services/src/Nexus.DbMigrator/Commands/MigrationCommand.cs)及站点配置。以集成代码 `bcfd733` 在本机验证，后续仅变更文档。

- Build Verification 按指南在 aspnet-core 还原、以 Release 构建解决方案，零警告、零错误。发布 DbMigrator、File API、Worker 和 WebGateway，四项主程序集均存在。前端复用[评审修复验证](../../explorer/changes/0009-review.md)，对应代码未变。
- Static Analysis 按指南运行 Release 架构检查，158 项通过。检查本次文档目录、相对链接和命令语法，核对 20 张工单及 63 条验收记录。
- Integration Test 按指南运行 MigrationTests 和 HostTests，2 项通过。另以独立 PostgreSQL 16.16 运行发布的迁移程序两次，前后 22 条迁移记录一致，末项为 CleanupInventory。导出备份并读取目录成功。以回环地址启动发布的 API 和 Worker，存活探针返回 Healthy，无凭据文件列表返回 401，Cleanup 任务完成。测试进程和数据库已停止。

本轮未对真实站点进行发布或恢复演练。双存储与网关回归见[传输记录](0018-review.md)，升级和回退、容量全量及校准的差异见[归档记录](../../organization/changes/0012-review.md)。
