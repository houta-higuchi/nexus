Status: ready-for-agent
Blocked by: 02, 10

# 16: PDF 页面预览与区域高亮

**What to build**

用户选定文字版 PDF 提问，从回答打开原版页面并核验对应区域。File 逐次检查预览用途，助手标明文字覆盖范围。

指定文件问答 · 增量规格用户故事 25～27、29 · 验收 T13、T15、T16、R1

**责任模块**　File、AI、Knowledge、助手前端

**原工单关联**　复用 AI 21、32 的样本及页区定位，补齐真实受控预览。

**不涉及范围**　不返回完整 PDF 代替局部预览，不开启 OCR 或将预览资格等同下载许可。

## 验收条件

- [x] Integration Test · 用户从 V3 的 75℃ 引用打开第 32 页，核对高亮对应 E001 而非 E002。发布 V4 后原引用仍指向 V3，重启后定位稳定。
- [x] Integration Test · 仅有问答许可时响应无整页、截图或原件。有预览许可时仅交付获准页图，撤销后再打开不得命中旧缓存。
- [x] Integration Test · 设备照片和部分扫描页面明确显示覆盖限制。依赖未分析图纸的问题回答无法判断。纯扫描件拒绝分析，上述首批请求均无 OCR 调用。
- [x] Integration Test · 伪造页码、版本、证据标识或修改所属会话，均得不到未授权页面、位置或标题。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-27　[Assistant 0088](../../../docs/ai/assistant/changes/0088-pdf-preview.md)、[File 0020](../../../docs/file/authorization/changes/0020-pdf-preview.md)及 [IAM 0162](../../../docs/iam/authorization/changes/0162-pdf-preview.md)记录隔离联调。基线 e07e0be8 上，[PDF 用例](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FilePdfBrowserTests.cs)、[文本预览回归](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FilePreviewBrowserTests.cs)及 IAM 架构合计 7/7 通过。真实 SSO、IAM、网关和 File 核对 V3 的 E001 为 75℃，高亮不含 E002。发布 V4 后重启助手仍取得同一张第 32 页 PNG。越权和参数篡改未取得页面，撤销预览后原问答只保留许可内的事实与定位。图纸、照片和部分扫描明确提示覆盖缺口，依赖图纸和纯扫描的问题均未触发模型。解析进程 8/8 核对文字层、单页渲染和 PDF 零 OCR。Node 定向测试 31/31 通过。

[工单 23 可复用的站点与版本](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md#pdf-问答与单页预览)保留同一文件 V3、V4 和 V5。完整 T10、T16 与生产放行仍待专项验收。

同步工单 21 至 46fa9f58 后，Node 定向测试 31/31、助手页面 16/16、IAM 架构 5/5、.NET 通用架构 183/183。受影响工程构建、类型、依赖与清单检查通过。真实登录联调结果来自 e07e0be8，不代表企业资料、完整 T10、T16 或生产已放行。
