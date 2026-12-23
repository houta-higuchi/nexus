# 0027 IAM 手写公开类型分文件

## 背景与变更内容

[工单 01](../../../../.scratch/dotnet-structure/issues/01-layout.md) 要求公开类型独占同名文件。基线 `1361c4b` 的 IAM 用户、会话、注册等类型共用源码文件，部分输入和输出归在同一文件，查询投影与仓储接口也未分开。按消费方和职责移动声明，更新项目说明与关联测试路径。

## 范围与影响分析

涉及 IAM 契约、领域、EF Core 设计时工厂和集成测试。先拆出同文件的 DesignFactory，保留现有 Persistence 目录，EF 配置整理留给工单 03。无新增依赖。核对文件名、程序集、公开签名及序列化和审计标记，使用现有架构、业务和浏览器测试验证装配与功能。

## 不涉及范围

不调整公开 API、命名空间、分页模型、权限、数据库模型、迁移或宿主，保留现有类型名与业务行为。

## 实施结果

- 分拆 17 个混合文件，契约按消费方放入业务的 Inputs、Outputs 或共享 Pagination。注册中的 ApplicationInput 和 ClientInput 继续兼作查询结果。领域服务、仓储接口、查询投影、结果和会话状态各自独立。分离 DesignFactory 和 BrowserFactAttribute，将六个相关测试文件按用户、角色、注册和审计归类。更新四份项目 README。
- Static Analysis 使用临时 Roslyn 工具遍历 Nexus.slnx 的 16 个项目，排除构建产物和迁移。基线 17 处冲突，拆分后 148 个含手写公开类型的文件均仅有一个公开顶级类型，IAM 文件名全部与类型名一致。对两次构建的程序集元数据排序比对，155 个公开类型、761 个公开成员、依赖和嵌入资源清单一致。按程序集比对手写公开声明的语法令牌，含特性与实现，未发现差异。
- Build Verification 在 `aspnet-core/` 运行 `dotnet restore Nexus.slnx` 与 `dotnet build Nexus.slnx --no-restore`，基线和修改后均为 0 警告、0 错误。检查后端 README、工单和本记录中的本地链接，全部有效。`git diff --cached --check` 通过。
- 在 `aspnet-core/` 使用 `DOTNET_PROCESSOR_COUNT=2 NEXUS_BROWSER=1 Logging__LogLevel__Default=Warning dotnet test Nexus.slnx --no-build --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false`，领域 10 项、应用 9 项、持久化 2 项、集成 44 项通过，0 失败、0 跳过。包括 ApplicationContractsTests、ArchitectureTests 和 15 项浏览器场景。另行通过 `dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter "FullyQualifiedName~ArchitectureTests|FullyQualifiedName~BootstrapTests"` 复测 5 项。
- 全量回归中部分浏览器测试在 Chrome 退出后留下 Playwright 驱动，核实工作树、父进程及无浏览器子进程后释放滞留驱动。单独使用 `DOTNET_PROCESSOR_COUNT=1 NEXUS_BROWSER=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter "FullyQualifiedName~OnlineBrowserTests|FullyQualifiedName~Administrator_enters_IAM_with_password_alone_after_first_change"` 复测两个场景，均通过。复测时管理员登录场景的驱动也曾滞留。
