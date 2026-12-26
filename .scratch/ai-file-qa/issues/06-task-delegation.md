Status: ready-for-agent
Blocked by: 01

# 06: 后台任务委派读取文件

**What to build**

已正式提交的任务在用户退出后仍可按当前权限读取指定版本。每次执行复核发起关系，向 IAM 申请本次短期任务委派证明，再由 File 独立复核。

指定文件问答 · 增量规格用户故事 8、16 · 验收 T10、T12

**责任模块**　IAM、AI 任务执行器、File

**原工单关联**　AI 14、17。复用 IAM 授权 34 的受保护发起关系，补齐跨服务证明。

**不涉及范围**　不延长登录会话，不保存用户令牌，不回退到系统或索引身份。

## 验收条件

- [x] Integration Test · 提交后退出 SSO，另一执行器恢复获准任务并读取 V3。退出状态不能取结果，重新登录并通过当前授权才可取回。
- [x] Integration Test · 仅凭任务标识、发起关系或用户标识不能读取。替换发起人、任务、调用服务、目标、文件、版本或用途均拒绝。
- [x] Integration Test · 证明过期或跨调用复用均拒绝。重试和重启重新申请，撤权、账号停用、任务取消或资格不明后无新的受限读取。
- [x] Integration Test · 核对提交、准入和读取审计，普通队列只传任务标识，凭据和发起证明不进入消息、日志及前端。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[任务来源](../../../docs/iam/authorization/changes/0151-task-delegation.md)、[Worker 许可](../../../docs/file/authorization/changes/0009-task-delegation.md)和[助手任务](../../../docs/ai/assistant/changes/0076-task-delegation.md)已完成隔离验证。开启 NEXUS_NODE_FILE_ACCESS=1 的 TaskDelegationTests 通过 1/1。经真实 SSO 登出后由新 Node 进程恢复，IAM 两次专机回查，File 交付 V3，原会话不能取回处理结果。重新登录按当前在线资格取回，撤权后拒绝。核对换参、重放、过期、重试、任务取消、停用、回查资格不明、队列载荷和两跳审计。IAM 架构及原任务回归 9/9，受影响工程构建与 Node 依赖、类型检查通过。测试用私有管道转送 HTTP 请求，仅验证任务链路，未开放生产或正式问答。
