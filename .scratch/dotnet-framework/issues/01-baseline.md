Status: ready-for-agent
Blocked by: None

# 01 冻结结构重构后的兼容基线

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q74–76 · [结构重构验收](../../dotnet-structure/issues/10-checks.md)

## 实施基线与对照清单

**现有入口**　dotnet-structure 工单 09、10，Nexus.slnx，ArchitectureTests，IAM 设计及部署文档。

核对最终集成 SHA、干净工作树和 06–10 的变更记录。从实际解决方案定位项目，记录程序集、公开契约、路由、错误码、迁移快照、宿主及外部依赖。给尚未覆盖的关键行为补特征测试。

**验收示例**　同一次强制退出被拒绝时只产生一条关联拒绝审计。

## 技术约束与不涉及范围

记录现有行为与允许新增的可信传播行为，后续差异按此判定。

**不涉及范围**　调整产品行为、重复搬迁目录。

## 验收条件

- [x] Build Verification 构建并发布现有宿主，记录基线 SHA 和产物入口。
- [x] Integration Test 保存可重跑的授权、审计次数、协议与模型基线，结构任务未收口时不得进入后续工单。
- [x] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments

- [变更记录 0002](../../../docs/dotnet/framework/changes/0002-baseline.md) 已核对结构工单 06–10、最终集成 `b067117` 与本地 main `ac45f34`。从 `nexus-framework-integration` 的 `38066fd` 建立独立工作树。未增加项目、包或模块依赖。
- 在 aspnet-core 使用 SDK 10.0.107 执行 `dotnet restore Nexus.slnx`、`dotnet build Nexus.slnx -m:1 --no-restore`，0 警告、0 错误。按[兼容基线](../../../aspnet-core/docs/framework/baseline.md#重跑专项)逐个执行 `dotnet publish "$csproj" -m:1 --no-restore -c Release -o "$out"`，四个宿主均成功，入口为 `obj/baseline/publish/<程序集名>/<程序集名>.dll`。
- 使用上述基线中的筛选条件执行 `dotnet test Nexus.slnx -m:1 --no-build --logger trx --results-directory obj/baseline/tests --filter …`。四份 TRX 确认 26 项通过，0 失败、0 跳过，覆盖直接授权、HTTP 拒绝与成功审计关联、OIDC、网关、迁移和架构。错配关联 ID 的负对照单独执行，按预期失败。未选择浏览器和全量回归，发布产物启动留给最终验收。
- 本单集成提交 `a05f404` 已纳入 `nexus-framework-integration`。[工单 19](19-acceptance.md) 汇总联合回归与发布结果。
