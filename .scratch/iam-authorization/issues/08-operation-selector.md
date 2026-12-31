Status: ready-for-agent
Blocked by: 07

# 08: 根据参数识别 API 操作

**What to build**

通过受控示例入口分别授权批量移动和删除，允许管理员从同一组操作中只开放移动。

阶段 P2 · 规格用户故事 10 · 验收 T02、T04、T21

**不涉及范围**　不扫描大型上传正文，不在此工单切换生产 File 入口。

## 验收条件

- [x] Integration Test · T04　测试路径参数、单值查询和有大小上限的 JSON 枚举。仅允许移动时移动成功、删除在网关被拒，后端收到的删除请求为零。
- [x] Integration Test · T04　缺失、重复、未知或超限的判别值无法触发业务操作。网关和后端解析结果不一致时禁止执行。
- [x] Integration Test · T04　同路径不同方法、静态操作段与 UUID 详情、暂停和重试分别匹配。大文件按路由判断，不要求读取完整正文。
- [x] Integration Test · T02　有交集的操作枚举及缺少上限的 JSON 选择器不得发布，已生效版本保持可用。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 · [0108 变更与验证记录](../../../docs/iam/authorization/changes/0108-operation-selector.md)。从 `66ceca1` 开始，同步 `963fbc2`。网关与受控服务按[同一规则](../../../docs/iam/authorization/api-permission.md#兼容入口的选择器)识别操作，File 生产路由保持原样。
- T04、T02 · [OperationSelectorTests](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/OperationSelectorTests.cs) 经真实 WebGateway 验证三类枚举、删除零到达、直连和部署不一致拒绝、方法与约束分流、流式上传。冲突或无上限的 JSON 声明被拒，原版本继续可用。
- T21 · IAM 集成工程构建通过，既有 PositionApiTests.cs 第 67 行 CS8604。联合专项 14/14，集成同步后复测 10/10，通用架构 159/159。HTTP 客户端首轮取消与超时分类一项失败，同产物复跑 14/14。未执行全量回归。
