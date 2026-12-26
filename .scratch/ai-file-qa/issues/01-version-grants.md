Status: ready-for-agent
Blocked by: None

# 01: 按角色与组织授予指定版本许可

**What to build**

管理员按角色、授权组织、文件版本和用途配置许可。IAM 向 File 返回本次适用的有效分配，File 本地核对实际版本资格。

指定文件问答 · 增量规格用户故事 1～3、5 · 验收 T10

**责任模块**　IAM、File、File Admin

**原工单关联**　AI 17 的资源授权前置。沿用 IAM 授权 43 的站点验证，补齐指定版本判定。

**不涉及范围**　不直接给个人授权，不实现目录继承、整文件授权或跨服务委派。

## 验收条件

- [x] Integration Test · 在 File Admin 给一厂质量工程师授权 V3 问答，刷新后仍有效。二厂同名角色、V2 和 V4 均无此许可。只查询资格时不附送原文。
- [x] Integration Test · 分别配置预览、下载、问答、索引许可，验证互不授予。全局分配仅能匹配明确授予它的范围。撤回唯一许可后下次查询拒绝。
- [x] Integration Test · 普通用户经网关及直调均不能变更授权。伪造角色、缺少来源或强制约束不可解释时拒绝，核对持久状态和审计。
- [x] Unit Test · 每份分配保留角色、组织、来源、功能、用途和强制约束的关联，不能拼接不同分配的权限。
- [x] Static Analysis · 核对管理和查询入口、路由、清单、执行器及独立发布权限，File 不复制全量角色，IAM 不代管文件许可。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-26　用户已批准按评审稿实施并验证。[File 0004](../../../docs/file/authorization/changes/0004-version-grants-implementation.md)和 [IAM 0146](../../../docs/iam/authorization/changes/0146-file-version-implementation.md)记录启用步骤、边界和复验。真实隔离 IAM、File、用户与机器网关及 File Admin 浏览器专项通过 3/3。给一厂质量工程师授予 V3 问答后刷新、撤回和重授，二厂、V2、V4 和同内容副本仍被拒绝。已核对全局和组织边界、四种用途、拒绝时无写入、状态回读、撤权及审计。只验证 01 约定的资格与管理操作，不代表委派、内容交付、T10 整体或生产切换通过。
