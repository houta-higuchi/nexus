Status: ready-for-agent
Blocked by: 10

# 17: 原件下载独立授权

**What to build**

用户从获准回答请求原件时，File 按实际版本重新核验下载用途。页面与服务均尊重当前资格。

指定文件问答 · 增量规格用户故事 30～31 · 验收 T10、T15、R0

**责任模块**　File、AI、助手前端

**原工单关联**　补齐 AI 17、31、32 的真实指定版本下载与撤权验证。

**不涉及范围**　不以预览、问答或任务成功授予下载权，不公开物理存储地址。

## 验收条件

- [x] Integration Test · 下载获准的 V3，发布 V4 后再次操作仍取得可区分的 V3 原件。分别验证经网关及目标服务的实际版本判定。
- [x] Integration Test · 仅问答或预览获准时无下载能力。篡改文件、版本或借用其他用户的引用均不交付原件。
- [x] Integration Test · 先成功再撤销下载许可，旧会话重试与新请求都被拒。授权故障时无文件名、下载头、内容、地址或重定向，检查审计结果。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0089](../../../docs/ai/assistant/changes/0089-original-download.md)、[File 0021](../../../docs/file/authorization/changes/0021-original-download.md)、[IAM 0163](../../../docs/iam/authorization/changes/0163-original-download.md)记录隔离实施和[真实联调](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileDownloadBrowserTests.cs)。基线 504c5d4f 经网关和服务直调在 V4 发布后仍取 V3。单撤机器下载功能、恢复后再撤用户 File 许可、跨账号、篡改和鉴权中断均未交付原件。预览和问答不授予下载权。下载联调与 IAM 架构 6/6，.NET 通用架构 183/183，Node 29/29，Chrome 下载专项 1/1。构建、类型、依赖、清单、OpenAPI 和文档链接校验通过。完整 T10 与正式 T16 另行验收。
