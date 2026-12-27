# 0025 排查 staging 合并检查失败

## 变更背景

[PR #1](https://github.com/houta-higuchi/nexus/pull/1) 的[首次完整检查](https://github.com/houta-higuchi/nexus/actions/runs/51938028809)运行了 651 个 .NET 用例，其中 7 个失败。公开日志过滤后只看到 6 个用例名，缺少错误位置。

## 变更内容

在报告中提供不含参数和原始异常文本的失败位置。用隔离夹具复现文件上传重放和 IAM 登录相关失败，根据证据修正验证环境或实现。合并前重新验证，合并后核对实际运行版本并检查业务流程。

## 变更范围

部署验证工具、相关的 File 与 IAM 验收场景以及运行说明。上传响应契约及其单元测试改动按用途检查浏览器、磁盘与 S3 找回。为托管执行器准备与现有脚本配套的 SeaweedFS 4.59。预览渲染与历史容量专项继续用于对应实现、全量及定时检查。仅修复影响现有发布验收的缺陷。

## 不涉及范围

不修改 main、不调整数据结构和权限、不引入备份或公开入口。不跳过失败用例，不上传原始 TRX、浏览器页面和凭据。

## 影响分析

托管存储验证只在临时目录下载固定摘要的 Linux 工具并使用回环实例。公开报告限于用例标识、错误类别和源文件行号。真实发布会短时重启 B 的应用。继续沿用 A 的服务和 B 的受限发布入口。

## 最终实施结果

[会话过期时间](../../../file/upload/changes/0020-session-time.md)已按数据库精度输出。本地部署工具通过 86 项测试，40 个源文件类型检查通过。已在隔离 Linux 容器复核 SeaweedFS 版本与下载摘要。[第二次完整检查](https://github.com/houta-higuchi/nexus/actions/runs/51941484707)的 8 个浏览器失败均发生在打开登录页或等待登录表单阶段。两轮失败名单不固定。准备在 BrowserFixture 中让 Chrome 对三个测试域名都使用夹具分配端口时使用的 IPv4 回环，记录有限的网络错误分类。保留 HTTPS、独立域名、原断言和超时，不修改应用登录语义。

[第三次分支验证](https://github.com/houta-higuchi/nexus/actions/runs/51944272338)已通过文件重放，但 Chrome 报告 IAM 脚本与登录页均出现 ERR_NETWORK_CHANGED。固定回环解析未能消除网络变化。测试不断建立和销毁 Docker 虚拟网卡。按 [Linux 网络参数说明](https://docs.kernel.org/networking/ip-sysctl.html)，只在 GitHub 临时验证机检查期间令新接口不自动生成 IPv6 链路本地地址，退出时恢复默认值。保持既有网卡、回环、开发机和 A、B 不变。不增加失败重试。

[PR #1 合并前验证](https://github.com/houta-higuchi/nexus/actions/runs/51947179573)与[合并后验证](https://github.com/houta-higuchi/nexus/actions/runs/51949645951)均通过 652 项 .NET 检查和 50 项 S3 专项，缺失、失败与跳过均为零。已复核合并提交 62b06050 的报告和打包步骤。合并后的部署身份被 GitHub 环境拒绝，后续处理见[分支事件](0026-staging-event.md)。
