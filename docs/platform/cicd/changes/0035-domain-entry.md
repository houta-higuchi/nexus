# 0035 四域名隔离入口

## 变更背景

按[确认规格](0030-domain-spec.md)和[集成范围](0033-domain-integration.md)实施 [#302](https://github.com/houta-higuchi/nexus/issues/302)，为登录、换证和发布检查提供共同入口。

## 变更内容

在部署工具中为 B 提供两阶段 Nginx 入口与候选校验，沿用锁定镜像、三站 HTTPS 回源和私有访问约束。用短期测试证书、回环地址及样本服务复验。

## 变更范围

部署入口、测试、工程登记与当前部署说明。按已确认的[验收边界](../domain-spec.md)逐项测试。Build Verification 通过目标镜像核对候选配置与证书组合，不能证明实际路由正确。Integration Test 通过 HTTP、HTTPS、浏览器和原私有通道验证路由及拒绝结果，不能证明真实业务准入或外网可达。

## 不涉及范围

不操作线上、真实 DNS、证书签发、发布流水线、业务数据或应用登记。不改现行 SSH 配置，不开放公网。

## 影响分析

公开 GET / 仅导航至固定门户。HTTP-01 仅供登记名称验证。SSO、IAM 和 File 继续使用原站点、可信上游和应用鉴权，入口不授予任何业务权限。内部服务不映射宿主端口。无新增运行时业务依赖。

## 最终实施结果

2026-12-27（上海时间）基于 `075a6116` 建立独立工作树，已合入 `d8592f62`。macOS x86_64、Docker Desktop 4.7.0、Docker Engine 20.10.14、OpenSSL 3.6.3、Python 3.9.6、Node.js 24.19.0、playwright-core 1.56.1、Firefox 142.0.1。使用 [镜像清单](../../../../deploy/inventory/cloud-images.json)中 Nginx 的相同摘要 `sha256:83cc137be6094da4a311e2882a048eb15d463ff06250f4c05dd611d27468bdce`，从 Docker Hub 获取，实际为 Linux amd64 Nginx 1.30.9。SSH 测试容器在本地 Ubuntu 24.04 预检镜像中加入 Ubuntu 的 netcat-openbsd 1.226-1ubuntu2。

[入口实现](../../../../deploy/domain_entry.py)与[复测说明](../../../../deploy/README.md#四域名隔离入口)供后续隔离联调复用。测试分别观察候选切换、实际证书、站点响应及[浏览器页面](../../../../deploy/tests/domain_browser.cjs)。按公开入口逐项先复现失败再实现。初始代理未保留外部主机名且采信传入的转发头，现按站点固定 TLS 回源并仅传递必要业务头。保留 Content-Type、Cookie、Authorization、Origin、两种 CSRF 头及 Range、If-Range。根域及 HTTP 导航均不使用请求参数构造跳转。

| 类型 | 场景及预期 | 实际结果 |
| --- | --- | --- |
| Static Analysis | 仅 B 提供站点，内部与管理服务保持私有 | 计划识别 547 项。仅 B 有 loopback Nginx，三站依赖为认证中心与两个 WebGateway。现行私有配置、业务清单与权限映射未变 |
| Build Verification | 错误候选不能替换原入口 | 错配 IAM 与 File、证书与密钥不匹配、缺少两个主机名、上游 CA 错误分别被拒绝。每次重新握手均取得原版叶证书，三站仍返回各自的样本。有效候选通过目标镜像 nginx -t 与临时回环验证，重载后四个名称均拿到新版证书 |
| Integration Test | 四域名可信 HTTPS，根域仅固定导航 | 临时 Firefox 配置仅为本次测试导入 CA。四个 URL 均打开预期样本，根域 GET / 带查询时 302 至固定 SSO 首页。另用独立 TLS 客户端校验名称和链 |
| Integration Test | HTTP 分阶段，异常主机及写请求不代理 | 签发阶段仅四个登记名称可读取验证文件。HTTPS 阶段普通 GET / 可固定跳转。未知名称和裸 IP 握手失败，错误 Host、端口、SNI 与 Host 不一致、根域写入、明文协议回调均拒绝 |
| Integration Test | 固定上游、保留外部来源并清理伪造信息 | 三站观察到各自的 Host、Origin、HTTPS 与防伪头。传入的伪造来源、转发头及身份声明未保留。管理、内部和跨模块路径返回 403。Range 及 If-Range 保持，1,050,000 字节的表单与分片路径请求可进入测试上游，非上传路径返回 413。仅固定退出回访产生脱敏状态记录 |
| Integration Test | 私有三站仍可经原受限 SSH 模式访问 | 临时 Ubuntu sshd 使用按来源限制的站点公钥、固定主机指纹和强制 nc 命令。经回环 18443 校验三张独立私有证书，分别取回三个站点的样本。私有 Nginx 和业务上游均无直接宿主端口映射，再访问四个正式名称仍成功 |

2026-12-27 18:16 [隔离专项](../../../../deploy/tests/domain_entry_integration.py)整套 9 项通过，耗时 147.149 秒。首次 SSH 夹具自动生成多种主机密钥时未能及时读到 Ed25519 公钥，调整为显式生成单个临时主机密钥。随后单项复测在私有三站成功后的域名复查中出现一次连接重置，未确认原因。增加容器退出诊断并全量复测通过，未放宽身份、证书或状态断言。

合并 #301 时旧部署回归进程读取了更新前的登记表，报告缺少其两个新入口。集成基线稳定后用 Python 3.13.15 重跑部署回归 105 项通过。mypy 检查 46 个源文件通过。Shell 和 Node 语法、变更涉及的 48 处本地链接目标、新增锚点及目录检查通过。

仅验证受控样本入口，未验证真实业务登录、文件内容或自动续签。公网交付仍为 BLOCKED，实际开放另按 #279 办理。
