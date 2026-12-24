# 0008 建立 File 模块、独立宿主和迁移

## 变更背景

根据[已评审的工程边界](0005-api-worker-storage.md)和[工单 01](../../../../.scratch/file-management/issues/01-foundation.md)，为磁盘传输建立 .NET 运行与验证入口。

## 变更内容

新增七个 File 业务项目、四个测试项目、API 和 Worker。扩展架构规则及正反例。由 DbMigrator 显式选择 File 迁移，保持无参数时的 IAM 迁移和初始化行为。

## 变更范围

覆盖 Nexus.slnx、modules/file、两个 File 宿主、DbMigrator、架构测试和相关现行说明。解决方案首次编译显示新增 Nexus.File 命名空间遮蔽 System.IO.File，架构测试和 IAM 集成测试仅对报错的文件操作补全类型名。

## 不涉及范围

不提前建立工单 02 的业务表或实现传输、调度任务、存储提供程序、权限、网关和前端。不更新共享数据库，不调整 IAM 数据模型及已批准的架构决策。

## 影响分析

只允许 File.Storage 新增对 File.Domain 的模块内依赖。两个宿主复用现有框架和 File 模块，通过 Nacos 启动快照或本地配置独立装配。迁移宿主增加 File EF Core 依赖，独立命名连接串避免回落到 IAM，初始迁移登记 File 迁移历史。

## 测试边界

- Static Analysis 通过架构规则正反例和实际解决方案检查依赖方向，不覆盖运行时服务装配。
- Build Verification 构建解决方案并分别启动 API 和 Worker，核对模块加载及不执行迁移，不覆盖传输和后台任务。
- Integration Test 通过 DbMigrator 入口及隔离 PostgreSQL 验证 File 空库、重复执行与 IAM 回归，不操作共享数据库。

## 最终实施结果

七个模块项目、四个测试项目与两个宿主已加入解决方案。独立部署需设置 `ConnectionStrings__File`，在迁移宿主传入 `file`。无参数仍迁移 IAM 并执行原种子，`recover-admin` 单独执行。

架构规则先复现 File.Storage → File.Domain 被拒绝，限定例外后正反例通过。首次运行 File 迁移被当作管理员恢复命令拒绝，新增分支后，隔离 `nexus_file` 空库连续执行两次迁移历史一致。缺失宿主时启动测试无法编译，新增宿主后 API 健康检查、两端模块装配、命名连接及无迁移断言通过。

Build Verification 覆盖 62 个项目，零警告、零错误。架构检查 154 项、File 四个项目共 5 项通过，含 EF 模型与迁移快照一致性验证。迁移由独立安装的 dotnet-ef 10.0.6 生成，低于运行时 10.0.11，保留生成文件原貌。首次编译发现的命名空间冲突通过测试中限定 System.IO.File 类型名解决。业务范围与计划一致。

IAM 迁移、管理员恢复与架构回归 7 项，涉及文件操作的配置、网关回归 41 项均通过。各组无跳过，实测命令见[工单记录](../../../../.scratch/file-management/issues/01-foundation.md#comments)。未运行完整 IAM 浏览器套件，未改动浏览器流程。
