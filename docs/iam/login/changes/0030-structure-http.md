# 0030 IAM 管理 HTTP 控制器与权限特性归档

## 变更背景

[工单 04](../../../../.scratch/dotnet-structure/issues/04-http.md) 基于 `a538ded`。五个显式控制器已有业务命名空间，文件仍平铺在 Controllers 下，权限特性与过滤器共用一个文件。

## 变更内容与范围

按业务移动五个控制器，将 IamPermissionAttribute 单独归入 Attributes。核对远程操作、绑定及控制器契约，按需补充 HTTP 审计和回滚断言，更新 README。现有控制器直接使用契约 DTO，无需协议专有请求、响应或绑定器。

## 影响分析

文件路径会改变，需更新文档链接。保留类型全名、可见性、程序集依赖、路由及所有权限标记。以静态分析比对迁移前后结构、方法、参数和特性，通过真实 HTTP 宿主及隔离数据库验证控制器解析、状态码、审计和回滚。

## 不涉及范围

不更改认证、授权、拒绝审计、事务或异常转换的执行顺序。不改变应用服务、数据模型、公开协议、宿主装配、网关及前端。

## 实施结果

- 临时静态检查先报告五个业务目录下缺少对应控制器，再报告缺少独立特性文件。按业务移动后，五个源文件与基线逐字一致，分别实现并注入同一应用服务接口。将特性从 Filters/AdminFilter.cs 提取至 Attributes/IamPermissionAttribute.cs 后，两段声明及实现均与基线一致，继续使用 `Nexus.Iam.HttpApi` 命名空间。
- 对照 `a538ded` 核对全部 23 个操作（用户 9、角色 5、注册 7、会话 1、审计 1），HTTP 方法、路由模板、参数名与类型、请求体绑定、返回类型、权限及拒绝动作一致。契约、应用服务、模块装配与宿主无改动。通过 ABP API 描述与服务解析验证五组远程契约、四组本地契约的可见性。
- 通过审计 API 验证会话查询被拒、强制退出被拒和成功各记录一次，核对操作者与目标。弱密码重置返回 400 后，原密码仍能登录，未产生成功重置审计。首次将该登录断言放入原恢复测试触发每分钟 15 次账号限流（第 16 次返回 401），改用独立测试验证，两例复测通过。生产限流和原恢复流程未改动。
- 更新后端与 HttpApi 的 README。无协议专有参数，未新增请求、响应和绑定器。实施范围与计划一致。

## 验证

在 aspnet-core 下执行。16 个项目构建通过，0 警告、0 错误。架构和 HTTP 专项 24 项通过，0 失败、0 跳过。覆盖五类控制器的宿主请求、未认证、越权、业务冲突、回滚与审计。浏览器及其余全量回归留给工单 10。

```sh
export DOTNET_PROCESSOR_COUNT=2 Logging__LogLevel__Default=Warning
dotnet restore Nexus.slnx
dotnet build Nexus.slnx --no-restore
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~UserManagementTests|FullyQualifiedName~RoleTests|FullyQualifiedName~RegistrationTests|FullyQualifiedName~AdminDevicesTests|FullyQualifiedName~ProtectionTests|FullyQualifiedName~Audit_requires_current_grant|FullyQualifiedName~Security_events_survive' --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false
```
