# 0003 配置中心接入审查修正

## 变更背景

[配置中心接入](0002-implementation.md)审查发现，回环 HTTP 请求可能经系统代理发送凭据，审计保留期转换错误可能在日志中暴露原值。现有路由检查还会误报普通业务配置接口，漏掉通过其他路由按键读取宿主配置的处理器。

## 变更内容

回环 HTTP 直连，保留 HTTPS 代理行为。IAM API 宿主保护审计清理配置转换诊断，保留其他错误信息。收窄路由检查，识别通用读取。统一测试命名、超时和取消，复用测试资源标识与数据库引导，补充验证文档。

## 变更范围

本次为功能修正，涉及 Framework Nacos 读取、IAM API 后台清理、集成测试与相关文档。沿用[规格](../../../../.scratch/framework-configuration-center/spec.md)确认的验收入口。

- 通过 `IamHost.CreateAsync` 和受控 HTTP 端点验证请求绕过代理，通过实际宿主日志验证敏感标记不外泄。真实服务鉴权由集成分支复验。
- 通过架构测试正反例验证业务路由与配置读取边界。源码检查不能替代对动态路由和跨方法数据流的评审。

## 不涉及范围

不改变审计规则、业务模块、数据库、对外 API、前端、部署边界及架构决策，不新增依赖。

## 影响分析

仅回环测试允许 HTTP，代理设置不再影响此类请求。保留期配置有误时仍拒绝清理，日志仅应指出无效配置键。测试共用数据库初始化逻辑，各实例独立。

## 最终实施结果

已修正回环代理、清理配置转换和路由检查，补齐测试与说明。宿主在清理任务进入 ABP 之前仅试绑定整数，转换异常不附带原始异常。正数校验与默认值仍由既有应用服务处理。静态规则保留对配置中心与通用配置路径的检查，另外识别 Minimal API 内联处理器按动态键读取或枚举 `IConfiguration` 的情形。真实测试夹具使用显式时限和取消令牌，保留原有断网断言。

代理回归用例在修正前经受控代理返回 HTTP 403。首次编译期间新建的数据库夹具未被当次 MSBuild 纳入，重新加载工程后编译通过。机器高负载，路由和日志回归在修正后合并验证。已核对五份文档的 55 处相对链接及所在目录。

在 `aspnet-core/` 下设置 `DOTNET_PROCESSOR_COUNT=1` 并执行 `dotnet build Nexus.slnx --no-restore -m:1`，0 警告、0 错误。原架构测试筛选包含数据库场景，为避免与容器联调争用资源，中止后改用下列命令，86 项通过，0 失败、0 跳过。

```sh
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~StructureRuleTests|FullyQualifiedName~Solution_projects_and_source_files|FullyQualifiedName~LoopbackLogin|FullyQualifiedName~CleanupReports'
```

真实服务和数据库回归由集成分支复验，见 0002 实施记录。
