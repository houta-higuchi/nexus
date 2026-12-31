Status: ready-for-agent
Blocked by: 39, 41

# 43: File 存量入口迁移

**What to build**

发布负责人按已评审清单切换 File 存量入口和任务。授权后的浏览、上传、下载和批量操作保持预期，迁移不扩大匿名范围。

阶段 P9 · 规格用户故事 71 · 验收 T19、T20、T21

**不涉及范围**　未决的目录、标签、多目录写入规则留待单独评审，不部署现场网关，不开放生产匿名上传。

## 验收条件

- [x] Integration Test · T20　按既有应用准入、工作台功能和获准的业务操作回放。存在未知授权差异的入口不能切换，已切换入口不从旧权限补授。
- [x] Integration Test · T19　验证普通与分片上传、文件读取及批量任务的调用资格。匿名联调仅在明确允许的开发或测试场景生效，不能扩展到浏览和删除。
- [x] Integration Test · T20　分批切换再回退，保留撤权和原有审计链。IAM 管理入口结果不变，文件范围未明确时不得默认开放。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 · [0143 变更与验证记录](../../../docs/iam/authorization/changes/0143-file-migration.md)、[切换与相容回退](../../../docs/iam/authorization/file-migration.md)。仅在 Testing 隔离副本演练，无生产操作。
- T20 · [授权比对](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/GrantComparisonTests.cs) 4/4。新增逐项核对入口，未解释的放行扩大、未决范围、错版本和缺失映射阻止切换。[工作台回放](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMigrationTests.cs) 1/1，撤权后 403、错目录 503、相容回退后仍 403，IAM 管理查询及原角色审计保留。
- T19、T20 · 合入 `b8e34d9` 后传输、读取及 IAM 集成架构 7/7。普通、分片、批量调用、匿名边界、直调拒绝、按明确文件 ID 过滤总数和两种下载、回退后关闭读取与单独撤销应用准入均通过。
- T19、T21 · IAM 与 File 集成工程构建成功，保留 PositionApiTests.cs:67 既有 CS8604。旧上传与匿名配置 3/3，通用架构 159/159，最终批量任务及工作台复测 3/3。未修改前端。仅启用隔离演练，未决资源范围继续关闭。
