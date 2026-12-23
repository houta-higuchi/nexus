# 0037 统一登录工程结构审查修复

## 背景和变更内容

基于 [工单 10](../../../../.scratch/dotnet-structure/issues/10-checks.md) 集成版本 `00536d4`，补齐继承的控制器操作、多级业务命名空间与模块别名依赖的架构检查。明确角色名兼容行为与创建输入校验，核对注册服务的具名参数。按原超时及断言重新运行含浏览器的整轮回归。

## 变更范围和影响分析

限 IAM 的架构测试、角色输入契约、角色名共享长度常量与领域层引用、角色与注册应用服务、相关测试及说明。沿用现有依赖。先检查授权再校验角色名，保留领域校验、错误码、去除首尾空白的行为及旧更新请求。

## 不涉及范围

不改变公开 API 描述、JSON 字段、权限语义、领域规则、迁移、数据库、部署结构或前端，不放宽验收标准。

## 最终实施结果

- 控制器检查覆盖继承的公开操作，排除 `[NonAction]`、对象基础方法和资源释放接口。命名空间检查只省略已知的技术职责目录。模块入口检查解析同一源文件内可见的类型和特性别名。按反例先后复现 1、3、4 个错误判断，修复后对应专项分别 6、18、9 项通过。
- 先以角色 HTTP 测试核对原行为。应用服务授权后调用 `CreateRoleInput.Validate()`，验证去除首尾空白后的名称以及是否提供权限数组，允许空数组。输入和领域层共享 `RoleLimits.MaxNameLength`。更新兼容旧 `name` 字段，应用服务只传递权限修改。新测试覆盖无权请求、`Nexus.Iam:InvalidRole`、名称边界与旧请求的权限更新。
- 注册服务保留独立的创建与更新输入，构造业务应用和客户端时使用具名参数。同步契约、共享定义及目录与测试说明。
- Build Verification 全量构建 0 警告、0 错误。确认工单 10 前端版本一致后复用三个 dist，核验 Docker 和开发 HTTPS 证书。宿主提示开发证书未受信任，保留原系统信任设置。
- Unit Test、Static Analysis 和 Integration Test 同轮运行 157 项，全部通过，0 失败、0 跳过。应用层 20 项、领域层 10 项、持久化层 2 项、集成工程 125 项。集成工程含 72 项规则正反例、15 项浏览器场景。上轮超时的双网关续期场景在本轮通过。按四份 TRX 和源码中的 `[BrowserFact]` 核对覆盖，集成用例起止时间无重叠。
- 在线会话用例结束时，Chrome 已退出，Playwright 驱动滞留约 3 分钟。多次确认工作树路径、父进程、无子进程及日志停滞后，仅对该驱动发送 TERM。原用例在本轮通过，另用同一构建独立复测通过。整轮结果只统计 `obj/regression`，未与复测结果合并。未修改等待时限或既有断言。

在 aspnet-core 下执行以下命令，日志及 TRX 位于工作树的 obj 目录。

```sh
export DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx -m:1 --no-restore
export NEXUS_BROWSER=1
dotnet test Nexus.slnx --no-build -m:1 --logger 'console;verbosity=normal' --logger trx --results-directory "$PWD/obj/regression"
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~Sessions.OnlineBrowserTests' --logger 'console;verbosity=normal' --logger trx --results-directory "$PWD/obj/online-repeat"
```
