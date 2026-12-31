# 0116 写入与归属转移

## 变更背景

按[实施批准](0002-implementation.md)落实[工单 16](../../../../.scratch/iam-authorization/issues/16-write-boundaries.md)。已有查询范围不能单独证明拟写入状态、来源和目的地均合法。

## 变更内容与范围

通用执行组件按本次快照验证写入用途、默认归属、实际字段、旧行与新行。IAM 补充可信归属信息。隔离商品服务接入新增、编辑、转移及删除，持久化使用乐观并发条件。

## 不涉及范围

不新增生产商品接口，不操作共享库，不实现批量命令、逐行字段策略或调整业务状态规则。

## 影响分析

复用已发布的资源用途和组织任职，不引入新的模块依赖。默认归属和独立转移范围只用于对应写入。保留租户边界，授权快照生效后仍须阻止过时数据提交。

## 已确认测试边界

按[测试决策](../../../../.scratch/iam-authorization/spec.md#testing-decisions)，T10 通过真实 WebGateway、IAM 管理接口及隔离商品 HTTP 回读验证默认组织、伪造字段、编辑、删除、转移、404 与 403、并发交错和无副作用。不验证 SQL 文本或内部调用顺序。T11 静态检查普通商品方法，T21 构建相关 .NET 工程、执行专项及架构测试。

## 最终实施结果

按工单范围实施并完成专项验证。只装配隔离商品服务，未修改生产数据库或前端。无范围偏差。

基线 `f6c3275`。从 aspnet-core 使用 .NET 10.0.107、`DOTNET_PROCESSOR_COUNT=2`、`-m:1`，清除 `Audit__RetentionDays`。在首次还原并构建 IAM 集成工程后，按变更顺序增量构建受影响项目，再用 `dotnet vstest` 筛选商品写入用例。所有数据库和缓存均由测试容器提供。

- 新增入口首次运行 `ProductWriteTests` 时配置角色失败，清单尚无新增用途，管理接口返回 400。
- 补齐新增用途、快照和仓储后，`ProductWriteTests` 1/1 通过。按本人范围查询选中二厂看到 C、H，未选择组织看到 C、D、G、H。切换全局范围后也没有 I、J、K，确认拒绝其他组织及伪造字段的请求未落库。
- 旧记录用例首次构建缺少夹具的一厂标识与移除任职入口。补充后 `Existing_products` 因没有修改、删除用途而在配置角色时返回 400。为三种操作分别声明功能及可见性用途，转移独立设置来源与目的地范围。补充移除全部任职后仍有全局新增范围的场景。
- `ProductWriteTests` 2/2 通过。无任职时拒绝新增。修改缺失、隐藏、外租户商品均为 404，修改可见但无权的 A 返回 403。修改数量、转移 D 后，一厂合计 1，二厂合计 16。删除本人 D 后二厂恢复为 6。只允许来源、只允许目的地、转移夹带数量变更均被拒绝。
- `A_transfer_between` 在保存前注入另一次独立网关转移，修改旧行最初得到 204 而非 409。增加 PostgreSQL 行版本并映射并发异常后，专项 1/1 通过。先转移 D 再尝试提交原修改，先转移 A 再尝试提交原删除，两次均为 409。二厂 A、B、C、D 数量合计 15，未被原请求改写或删除。

### 构建、架构与回归

- `dotnet build test/Nexus.Architecture.Tests --no-restore -m:1` 构建 0 警告、0 错误。以 `dotnet vstest` 运行该工程 DLL，159/159 通过。静态检查在既有用户、组织和租户约束上，增加业务方法不得读取角色、持有商品数据库或直接执行保存、更新与删除。
- `dotnet build modules/iam/test/Nexus.Iam.IntegrationTests --no-dependencies --no-restore -m:1` 最终增量构建 0 警告、0 错误。此前编译源文件时出现已有的 `Organizations/PositionApiTests.cs:67` CS8604 可空参数警告。以 `dotnet vstest` 运行集成 DLL，筛选 `FullyQualifiedName~ProductWriteTests|FullyQualifiedName~Detail_edit_and_export|FullyQualifiedName~IntegrationTests.Architecture`，9/9 通过，均未跳过。未重复运行全量解决方案。
- 核对集成头仍为 `f6c3275`，检查功能目录、变更涉及文档的本地链接和 `git diff --check`。
