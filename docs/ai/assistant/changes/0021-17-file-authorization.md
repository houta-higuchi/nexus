# 0021 文件授权联调

## 变更背景

[工单 17](../../../../.scratch/ai-assistant/issues/17-file-authorization.md)要求把用户委派、索引机器和代表用户的任务身份分开，撤权或授权故障时停止新的受保护操作。遵循 [ADR 0002](../../adr/0002-evidence.md) 和 [T10](../tasks.md)。

## 变更内容

核对 IAM 授权集成分支与 File 公开契约。在 Node.js 提供可复用的文件操作授权边界，按单次操作确认受信身份、执行范围和具体版本。对已有机器令牌和任务准入协议提供客户端。以隔离样本从公开操作和外部服务边界验证快照、撤权、重试、缓存与故障。真实 IAM 与 File 联调单独记录。

## 变更范围

Node.js 工作区文件访问组件、测试、锁文件、Knowledge 设计、本记录和工单。

## 不涉及范围

不修改 IAM、File、ADR 或权限策略，不提供生产数据入口、替代委派、资源策略或存储访问，不使用真实凭据或企业资料。

## 影响分析

新增供宿主注入的技术组件，仅依赖 Node.js 和跨栈公开契约。IAM 授权分支 a3ebea0 的 31、34 提供机器凭据和任务准入。33、42、43 尚未验收，[File 逐资源权限](../../../file/authorization/changes/0002-defer.md)未接入。准入与资源授权分别检查，缺少任一所需契约时关闭真实读取。

## 最终实施结果

新增 [@nexus/file-access](../../../../nodejs/packages/file-access/src/index.ts)，实现固定文件版本、每次操作独立验证和授权失败时阻止交付。提供基于 fetch 的机器令牌申请和后台任务提交、执行准入客户端。同步[接入边界](../../knowledge/design.md)。服务、主体、范围和版本许可是 AI 内部接口，未虚构 File 网络协议。

- Build Verification、Static Analysis 通过。Node.js 24.19.0 和 pnpm 10.33.4 下按工单命令执行冻结安装、独立和全工作区构建、类型检查、依赖规则与反例测试。最小宿主回归通过。
- [操作测试](../../../../nodejs/packages/file-access/test/access.test.mjs)与[协议测试](../../../../nodejs/packages/file-access/test/iam.test.mjs)共 9 项隔离测试通过。新增测试曾复现异步期间替换目标、依赖异常外泄和取消后仍交付。当前读取绑定初始版本，未确认的权限和取消的读取不返回文件内容。协议验证只捕获传输边界的请求并注入响应。
- Integration Test T10 仍为 BLOCKED。复核 iam-authorization-integration 的 3bedbc6，工单 33、42、43 仍待验收。31、34 的机器与任务准入不能授予文件资源权限，现有 [File 版本下载](../../../file/upload/openapi.yaml)无法确认用户委派和版本范围。未接入实际服务，未验证真实缓存或下载。待委派与资源契约交付后，按工单三项在真实 IAM 和 File 隔离环境重跑。
