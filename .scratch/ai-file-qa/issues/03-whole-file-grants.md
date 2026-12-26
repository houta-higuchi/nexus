Status: ready-for-agent
Blocked by: 01

# 03: 整文件授权与剩余权限查询

**What to build**

管理员可显式授权同一文件的历史、当前和未来版本，查看各项来源和撤销后剩余的有效权限。

指定文件问答 · 增量规格用户故事 4、6～7 · 验收 T10、R0

**责任模块**　File、File Admin、IAM

**原工单关联**　AI 17、31。为逐版核验和最后一个许可来源撤销提供管理操作。

**不涉及范围**　不设置单版本拒绝规则，不改变无关角色、组织或用途。

## 验收条件

- [x] Integration Test · 对照指定 V3 和整文件授权，发布 V4 后只有整文件许可自动覆盖 V4。共享相同物理内容的另一文件不继承。
- [x] Integration Test · 撤回整文件授权后改授 V1、V2、V3、V5。核对 V4 和后续 V6 不在此项许可内，刷新后管理页面与实际判定一致。
- [x] Integration Test · 另一个有效角色仍授予 V4 时撤销一处仍可访问且显示来源。撤销最后一处后下次操作拒绝，核对变更审计。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-26　[File 0006](../../../docs/file/authorization/changes/0006-whole-grants.md)与 [IAM 0148](../../../docs/iam/authorization/changes/0148-whole-grants.md)记录实施和复验范围。设置 NEXUS_BROWSER=1 运行 [WholeGrantTests](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/WholeGrantTests.cs)，实际隔离 File Admin、用户网关、IAM 与 File 通过 1/1。切换前上传前三版及副本，切换后通过独立上传的不同内容和 File 测试夹具实际发布 V4～V6，保留 Transfer 只允许上传新文件的限制。验证整件只覆盖同一文件、指定版排除 V4 与 V6、两角色逐项撤销和审计。浏览器重新授予和刷新后能查到 V4 余权，撤回后自动复查为无权，刷新后与下一次用户请求一致。范围只含本票的站点许可管理，不代表 T10、R0 整体或生产切换完成。
