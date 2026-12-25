# 0126 资源继承与用途限制

## 变更背景

根据[实施批准](0002-implementation.md)和[工单 26](../../../../.scratch/iam-authorization/issues/26-resource-purposes.md)，补齐显式主从继承和关联资源用途隔离。主项的可见性不能自动授予关联客户的全部字段。

## 变更内容与范围

沿用清单、角色配置与行级和字段执行组件，检查继承及用途声明。通过隔离商品服务验证主项关联查询、子项直查、独立客户摘要及写入边界。

## 不涉及范围

不按外键推断权限，不制定 File 继承规则，不发布商品服务，不修改共享数据库或前端。

## 影响分析

使用已有公开契约，不引入模块间依赖。无有效主项或用途时关闭访问，内部关联和归属键不增加输出资格。

## 已确认测试边界

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，T01 通过清单发现验证继承环、字段上限和映射，不能证明运行时行过滤。T09 和 T15 经真实 WebGateway 与角色管理接口观察隔离商品查询、响应与写入后回读，不断言 SQL 或内部调用。通过公开执行组件补测未声明用途。T21 构建受影响工程并运行专项与架构检查。

## 最终实施结果

基线 `1340c61`。已按批准范围交付并通过工单专项。清单协议不变，本地继承声明需补齐实体关联属性。沿用角色页配置，不新增数据库迁移，不改动 File。没有范围偏差。

### 逐项验证记录

在 aspnet-core 下使用 .NET 10.0.107、`DOTNET_PROCESSOR_COUNT=2`、单节点 MSBuild，清除 `Audit__RetentionDays`，仅用隔离测试环境。IAM 集成工程路径为 `modules/iam/test/Nexus.Iam.IntegrationTests`。专项采用 `dotnet test <工程> -m:1 --no-restore --filter FullyQualifiedName~<筛选>` 或增量构建后用 `dotnet vstest <程序集> --TestCaseFilter:FullyQualifiedName~<筛选>`。

1. T01 首次运行 `Inheritance_without_a_mapped_parent_key` 未抛出预期异常。关联属性未纳入映射也可发现继承资源。增加本地 ForeignKey、ParentKey 及持久化映射与类型校验。复测 `MetadataDiscoveryTests` 23/23 通过，含继承环、字段上限缺失、实体和属性缺失。以 `uv run --offline --with openapi-spec-validator --with openapi-schema-validator --with pyyaml modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/check_contract.py` 检查发布协议与示例，含缺失 fieldCeiling 的反例，验证通过。

2. T09 `Parent_and_direct` 首次在保存明细角色时收到 400，清单尚无该用途。增加主项和子项独立范围、显式父键关联及网关端点。首次关联查询收到 500，按原商品 DTO 的方式为扩展字段投影增加无参构造后，复测 1/1 通过。一厂范围下关联与直查均仅返回螺母。只有全局子项权限时直查 404。增加主项全局范围可见二厂明细，孤立、外租户主项及外租户子项仍为 404。撤销关联用途不能借直查权限读取。当前适配器仅支持单级单键继承查询，未支持的路径拒绝。

3. T09、T15 `Order_customer_summary` 首次为订单和客户详情配置角色时返回 400。增加商品订单和独立客户资源，复用已有的 Create、Filter、Project 和 RequireChange 接口，复测 1/1 通过。客户详情的全局范围不能替代摘要权限。授予一厂摘要后仅输出客户甲名称，二厂及不存在的客户均为 404。地址、显式 null、组织键及名称均不能通过下单接口写入，拒绝后回读客户未变化，以同一订单号重新下单成功。

4. T01 执行边界 [ResourceUseTests](../../../../aspnet-core/framework/test/Nexus.Application.Tests/Authorization/ResourceUseTests.cs)。`An_undeclared_resource` 首次未抛出预期拒绝异常，尽管禁止了未声明用途，仍能误用商品详情计划查询已标记的客户实体。核对映射编码和直接访问的分类后，与 `FieldReadTests` 联合复测 3/3 通过。
5. T09 补测公开投影边界。单独对父项范围外的子项投影，`Child_field_grants` 首次未抛出预期拒绝异常。为授权快照绑定相同动作和用途的主项范围，缺失或未命中时拒绝。执行 `dotnet test framework/test/Nexus.Application.Tests -m:1 --no-restore -p:BuildProjectReferences=false --filter 'FullyQualifiedName~ResourceUseTests|FullyQualifiedName~FieldReadTests'`，已先增量构建 Nexus.Application，4/4 通过。

### 构建与联合回归

- 在 `1340c61` 上执行 `dotnet restore test/Nexus.Architecture.Tests -m:1` 和 `dotnet build test/Nexus.Architecture.Tests -m:1 --no-restore`，0 警告、0 错误。以 `dotnet vstest` 运行该程序集，159/159 通过，无跳过。覆盖普通商品方法、程序集依赖和源码结构。
- 执行 `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests -m:1 --no-restore` 构建受影响工程和依赖，0 错误。保留既有 `Organizations/PositionApiTests.cs:67` CS8604 可空参数警告。以 `dotnet vstest` 筛选 `FullyQualifiedName~ResourcePurposeTests|FullyQualifiedName~MetadataDiscoveryTests|FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~ProductFieldTests`，31/31 通过，无跳过。
- 检查变更文档相对链接、标题锚点、功能目录与 `git diff --check`。未重复运行解决方案全量回归。没有前端修改。
