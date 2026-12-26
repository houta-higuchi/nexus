# 0142 知识检索权限契约验证

## 变更背景

[工单 42](../../../../.scratch/iam-authorization/issues/42-retrieval-scope.md) 属于[已批准的 P9](0002-implementation.md)。旧索引的高相似度文档、其他人的热缓存和独立索引服务身份均不能替问答用户取得访问权。

## 变更内容与范围

功能验证。复用 [0118](0118-protected-queries.md) 的隔离商品宿主和 [0125](0125-project-membership.md) 的组织与项目关系，登记独立检索用途。用固定合成索引、受控重排和模型替身观察检索各阶段输入与结果。同步 IAM 授权接入说明、专项测试和工单。

## 不涉及范围

不修改生产授权协议、数据模型、真实部署和前端，不建设 Python 服务或 SDK，不调用真实模型、向量库和外部业务数据。

## 影响分析

只扩展 .NET 集成测试夹具，沿用公开清单、决策与角色接口，无新模块依赖。遵守[调用身份边界](../delegated-calls.md)，索引服务仅具独立处理合成数据的资格。问答按当前用户和用途重新鉴权，缓存命中不充当授权。

## 验证边界

依据[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)和工单验收逐项红绿。

- T19 经真实 WebGateway HTTP、IAM 管理与项目关系，观察合成候选、重排输入、模型输入、答案和引用。覆盖指定 ID、宽窄用户、撤权和提供者不可用，不检查 SQL、缓存键或私有方法。
- T19 经 AuthServer 机器令牌和 IAM 决策协议补测独立索引资格，验证不能替代用户权限。不代表真实 Python 互操作。
- T21 构建 IAM 集成测试工程，运行受影响专项和架构检查。缺少真实 Python 工程时单独记录 BLOCKED。

## 逐项验证

1. 写入最高相似度和指定 ID 用例。入口声明检查先报缺少 GET 路由。登记独立的 `IAM.Product.Retrieve` 和 `Product/Read/Retrieval`，经现有受控仓储过滤及字段投影。轻量 C# 探测起初报告 CS0246 缺少合成索引，补齐后 A、D 两份说明通过候选、重排、上下文、答案和引用比对。
2. 写入宽窄用户、撤销项目关系与字段访问用例。轻量探测先复现重复检索无缓存命中。接入夹具的有界内存缓存后，重复检索命中，宽用户可见 B、A 及成本，窄用户仅见 A 的普通说明，空范围返回空结果。
3. 写入服务身份与关系故障用例。轻量探测先复现未授权建索引前已有数据。改为冷启动空索引，只有 AuthServer 令牌与 IAM 机器决策通过才装载固定标识。空凭据得到 401，索引仍为空。探测使用临时 C# 程序，仅核对合成输入输出，正式 T19 另由集成工程执行。

## 构建与自动化测试

- 在 `aspnet-core/` 清除 `Audit__RetentionDays`，设置 `DOTNET_PROCESSOR_COUNT=2`，以 `-m:1` 串行构建与测试。初始基线 `b0386be` 的 IAM 集成工程构建通过，保留 PositionApiTests.cs:67 的 CS8604。首次专项的增量编译期间快进到 `401a9af`，编译未加载新增的 IamMigration.cs，报 CS0103，未进入测试。
- 在 `401a9af` 运行 `dotnet test test/Nexus.Architecture.Tests -m:1 -p:NuGetAudit=false`，176/176 通过。使用测试工程 README 指定的 `check_contract.py` 及其 OpenAPI 校验器，清单正反例与本工单独立索引清单均通过。
- 快进后重新执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore`，0 错误、1 条同一既有警告。对新构建的集成测试程序集执行 `dotnet vstest`，筛选 `FullyQualifiedName~RetrievalScopeTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Current_membership_changes_rows|FullyQualifiedName~Warm_cards_and_preloaded`。检索 3 项、IAM 宿主架构 5 项、项目成员变更及缓存回归各 1 项，共 10/10 通过，无跳过。未改前端，未运行全量回归。

## 最终实施结果

2026-12-26 完成工单规定的[隔离检索契约验证](../integration.md#隔离检索示例)。同一索引下，宽许可用户可见 B 和 A。限定一厂的用户仍能取得 A 和 D，最高相似度的 B 未挤占候选。指定 B 和 D 只得到 D，单独指定 B 得到空结果。撤销项目关系后下一次检索为空，撤销成本读取后说明不再带成本。用户缺少功能、机器尝试以自身资格问答或项目成员关系不可确认时均返回 403。没有调整批准范围。

真实 Python 接入验收单列为 `BLOCKED`。该工作树只有 [Python 规范](../../../../fast-api/AGENTS.md)，缺少 `fast-api/knowledgebase/` 工程。
