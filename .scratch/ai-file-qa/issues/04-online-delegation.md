Status: ready-for-agent
Blocked by: 01

# 04: 在线用户委派读取文件

**What to build**

AI 通过真实在线会话与面向 File 的服务身份申请本次委派。File 独立复核调用链和当前许可，向受信服务交付指定版本。

指定文件问答 · 增量规格用户故事 5、8 · 验收 T10

**责任模块**　IAM、File、AI

**原工单关联**　AI 17。复用 IAM 授权 33 的两跳复核，扩展到有组织约束的文件版本。

**不涉及范围**　不套用单记录报告许可，不给用户新增站点准入或原件下载权。

## 验收条件

- [x] Integration Test · 真实 IAM 签发、File 复核。用户和服务均有相应用途及范围时才可读取 V3。只查资格或元数据时不返回原文。
- [x] Integration Test · 在签发与目标复核之间分别撤销用户和服务的权限或终止原会话，已签发证明及新发起的读取均拒绝。
- [x] Integration Test · 替换来源、受众、文件、版本、调用方或用途均拒绝，直调不能自报主体。两跳审计可关联，用户登录令牌不传给 File，证明不进入日志。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-26　按[联合批准](../../../docs/ai/assistant/changes/0073-file-qa-approval.md)完成隔离联调。[IAM 0149](../../../docs/iam/authorization/changes/0149-online-delegation.md)、[File 0007](../../../docs/file/authorization/changes/0007-online-delegation.md)、[Assistant 0074](../../../docs/ai/assistant/changes/0074-online-delegation.md)记录实施范围与复验。真实 AuthServer、IAM、网关、File 和 Node 客户端专项通过 1/1。已验证 V3 固定版交付、双方撤权、退出、入参及主体替换、跨副本单次消费和两跳审计。未赋予用户 File 站点准入及下载权。其余身份、完整 T10 和生产切换仍需另验。
