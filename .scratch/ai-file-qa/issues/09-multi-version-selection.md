Status: ready-for-agent
Blocked by: 08

# 09: 多文件与同文件多版本选择

**What to build**

用户可带着多份资料或同一手册的不同版本进入助手。各入口以同一有序选择为准，刷新、编辑和追问不能扩大资料范围。

指定文件问答 · 增量规格用户故事 10～14 · 验收 T11

**责任模块**　File Admin、File、AI、助手前端

**原工单关联**　扩展 AI 18，复用 AI 12 的分支范围检查。

**不涉及范围**　不自动选最新版、补充全库资料或静默丢弃失效版本。

## 验收条件

- [x] Unit Test · 按文件与版本组合去重并保留首次出现的顺序，允许同文件 V2、V3 并存。验证去重后 1 项、10 项、空集、缺少版本和 11 项的边界。
- [x] Integration Test · 电脑与手机上核对选择、展示及实际提交的顺序和版本。刷新、编辑和追问保留范围，篡改版本或夹带额外来源被拒。
- [x] Integration Test · 任一版本撤权或失效，整体拒绝并提示重选。不能以部分有效项或其他来源继续发问，不能泄漏失效项内容。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[File 选版](../../../docs/file/authorization/changes/0013-multiple-file-launch.md)、[IAM 有序委派](../../../docs/iam/authorization/changes/0155-multiple-file-launch.md)、[助手多选](../../../docs/ai/assistant/changes/0081-multiple-file-launch.md)在隔离环境实施。File 应用测试 5/5，助手签发及既有接口 5/5，独立 PostgreSQL 绑定 1/1，.NET 架构 183/183。启动清单、Node 依赖检查、两端类型检查和受影响工程构建通过。

[真实浏览器联测](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileMultipleLaunchBrowserTests.cs) 1/1 通过。桌面和小屏经真实 SSO 依次选择 V3、V2 与另八份 TXT，核对实际提交、展示及刷新顺序。验证原始重复项过时、空集、缺少版本、去重后 11 项、同一请求换序及签发后换版或追加来源均被拒。最后一项失效后刷新及首次兑换均整体拒绝并提示重选，无部分资料泄露。第二项中的正式提问、编辑和追问由 [10](10-text-answer.md) 记录联测结果后勾选。本票不开放企业资料。

同一构建的 FileSelectionTests 与单版 FileLaunchBrowserTests 各 1/1，File Admin 版本许可回归 8/8，助手既有启动回归 1/1。复用同一基线已构建的 SSO 和 IAM Admin 静态资源。

2026-12-27　[10 真实联测](../../../docs/ai/assistant/changes/0082-text-answer.md)补齐第二项。V4 发布后从详情按顺序选择 V3 和 V2，小屏在真实 SSO 会话中提问、刷新、追问并编辑。分别显示 75℃ 和 65℃ 与各自第 4 行。保留原有序范围和分支父节点，改换顺序、其他会话父节点与附加来源均被拒。
