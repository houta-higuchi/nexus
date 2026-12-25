Status: ready-for-agent
Blocked by: 01

# 02: 清单升级与冲突保护

**What to build**

发布负责人在 IAM 比较前后清单，识别路由变更、管理员覆盖、停用项和新增能力，安全地激活相容版本。

阶段 P1 · 规格用户故事 5、6、14 · 验收 T01、T02、T21

**不涉及范围**　不改网关转发目标，不为已有角色自动补授新能力。

## 验收条件

- [x] Integration Test · T02　保留同编码改名、换路由后的授权历史和兼容覆盖。新增关联若扩大既有权限，未明确处理前不得放行。
- [x] Integration Test · T02　同版异内容、过期基线、删除仍被引用的字段、覆盖冲突及仅占位符不同的等价路由均拒绝激活，旧版本仍可读。
- [x] Integration Test · T02　两次并发升级只允许一个基线胜出。移除项停用并保留历史，迟到的旧版本不能回退当前目录。
- [x] Static Analysis · T01　按方法、路由约束和判别值核对候选清单，固定段与无冲突的 UUID 参数能够同时登记。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 2026-12-25 已登记[清单升级变更](../../../docs/iam/authorization/changes/0102-manifest-upgrade.md)，基线 66eeae6，沿用已确认的发布协议与管理查询边界。
- 后端升级保护与差异预检已验证。T01 路由 6 项、协议检查、架构 158 项、EF 5 项、IAM 集成 32 项通过，见[后端证据](../../../docs/iam/authorization/changes/0102-manifest-upgrade.md#验证结果)。待管理页构建和回归。
- 已在 IAM Admin [差异页](../../../apps/iam-admin/src/views/manifests/index.vue)比较当前与历史清单、预检候选冲突。类型检查、38 项浏览器测试、生产构建通过，无跳过。T21 已验证，见[实施结果](../../../docs/iam/authorization/changes/0102-manifest-upgrade.md#最终实施结果)。
