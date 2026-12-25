Status: ready-for-agent
Blocked by: 02, 06

# 07: API 管理与动态启停

**What to build**

管理员按应用、模块和分组检索 API，查看关联角色、发布版本和参数说明，批量调整普通关联、调用主体及启停状态。

阶段 P2 · 规格用户故事 7、13、14 · 验收 T02、T04、T21

**不涉及范围**　IAM 不编辑上游地址，不更改认证回调和内部票据入口。

## 验收条件

- [x] Integration Test · T04　页面可检索共享接口并展示生效角色。停用后下一请求不转发，重新启用仅恢复原授权范围，无需重启。
- [x] Integration Test · T04　对公开、认证、应用、功能、服务及委派入口的元数据验证声明上限。普通入口改匿名或放宽允许主体均失败，未支持的调用模式保持关闭。
- [x] Integration Test · T02　并发批量调整检测陈旧版本并展示差异，失败不留下部分变更，清单升级保留兼容的管理员覆盖。
- [x] Integration Test · T04　过期路由目录须刷新并重新匹配，无法取得兼容版本时不转发。部署的代理目标不因授权配置变更。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 · [0107 变更与验证记录](../../../docs/iam/authorization/changes/0107-api-catalog.md)。从 `1645180` 开始，已同步集成 `3fe9696`。
- T04 · [真实 WebGateway 与 IAM](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FeatureGrantTests.cs)覆盖六种入口声明上限、拒绝主体越界和改写代理目标、动态停用及恢复后刷新目录、清单角色和实际请求。与连续版本冲突、管理契约等专项合计 13/13。
- T02 · [双实例批量调整](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Manifests/ManifestTests.cs)验证同一基线只有一次成功，失败无部分变更，升级保留覆盖。[浏览器专项](../../../apps/iam-admin/tests/api-catalog.test.mjs)验证检索角色、参数、版本差异及重新读取后提交。
- T21 · IAM 集成工程构建通过，既有 PositionApiTests.cs 第 67 行 CS8604 警告。通用架构 158/158，IAM Admin 类型检查、Chrome 41/41 及生产构建通过。
