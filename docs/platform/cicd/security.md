# 从 IP 调试切换到域名访问

[方案入口](requirements.md) · [统一登录契约](../../iam/login/deployment.md) · [首次启动](deployment.md)

## 中国大陆访问边界

中国内地通过 IP 提供非经营性互联网信息服务也涉及备案。[工信部备案办法](https://www.miit.gov.cn/gyhxxhb/jgsj/cyzcyfgs/bmgz/xxtxl/art/2024/art_84a0cfa0ebd049bbbe751dca9a008e56.html)和[腾讯云备案场景](https://cloud.tencent.com/document/product/243/18910)说明了相关要求，腾讯云当前只支持用域名办理。个人调试阶段关闭公共网站入口，只有授权设备经 SSH 隧道访问。云主机公网可达不等于网站已获准对外开放。

| 模式 | SSO、IAM、File 入口 | 使用限制 |
| --- | --- | --- |
| IP 调试 | 同一 IPv4 的 HTTPS 443、8443、8444 | 仅受控通道、同一信任边界和隔离样本，独立测试配置 |
| 私有三站验收 | 三个不同内部主机名各走 HTTPS | 授权设备与容器均能解析并信任私有 CA，经隧道映射，按外部实际端口登记回调 |
| 正式域名 | sso.example.com、iam.example.com、file.example.com | 替换为自有域名，经接入商确认并完成备案后开放，按所在地要求办理后续手续 |

**IP 模式的限制**　[Cookie 不按端口隔离](https://www.rfc-editor.org/rfc/rfc6265.html#section-8.5)。三个 Cookie 各有不同名称，浏览器仍可能将它们一起发给同 IP 的其他端口。该模式不能满足[现有单站 Cookie 断言](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/FileSsoTests.cs)。保留原测试，在三个不同主机名上完成全量登录验收。IP 调试单独验证来源、精确回调、票据拒绝和退出，不承载日常真实数据。不得以更换端口规避备案或关闭证书校验。

## 切换顺序

1. 准备三个站点的 DNS、HTTPS 证书和内网解析。隧道内的 IP 测试证书含目标 IP 的 SAN，由受控设备信任。公网域名按下节申请和续签。若需要 HTTPS IP 跳转，须另有覆盖该 IP 的受信证书。[公网 IP 短期证书](https://letsencrypt.org/2026/01/15/6day-and-ip-general-availability)有效期 160 小时，须验证自动续签与重载。
2. 保存原站点、客户端、Issuer 和证书版本，停止新登录和文件写入，完成在途上传。修改发行者、两个 Home、应用登记、客户端精确回调 `/bff/callback` 和登出根地址。已存在的应用会被[初始化程序](../../../aspnet-core/services/src/Nexus.DbMigrator/Seeding/InitialSeed.cs)跳过，重跑迁移不会替换登记。通过 IAM 受控管理入口更新，保留受控恢复通道。
3. 同步重启受影响服务并要求重新登录。验证发现文档、网关到认证中心、认证中心到两站 `/bff/backchannel-logout` 的 HTTPS 可达性。检查完整登录、切换、撤权、登出和文件读写。失败时成组恢复地址、登记和证书。
4. 通过接入条件和安全验收后，再开放域名入口。允许 IP 跳转时将三个端口的浏览器 GET 导航分别转向固定站点首页，丢弃敏感查询串，拒绝未知 Host、写请求和协议回调。无合适证书或接入商不允许时保持 IP 入口关闭。IP 调试配置可单独恢复。

## Nginx 与域名证书

接入商允许对外开放且 DNS 已生效后，先在 80 端口仅为登记的域名提供 ACME HTTP-01 验证目录。用宿主机 [Certbot](https://eff-certbot.readthedocs.io/en/stable/using.html) 的 webroot 模式首次签发。取得证书后再启用 443，保留验证路径，其他 HTTP 导航仅重定向到各自固定的 HTTPS 地址。

持久化 ACME 账户、续期配置与证书。定时执行 `certbot renew`，通过 `--deploy-hook` 在成功更新后将对应证书链和私钥写入受限版本目录，按[入口更新顺序](deployment.md)校验并重载。检查线上证书的名称、序列号和到期时间。续签失败保留有效版本并告警。域名证书不覆盖裸 IP。

## 代理与服务身份

- [网关](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)严格检查 HTTPS、Host、端口、写入 Origin 和 X-Nexus-CSRF。Nginx 只接收登记的站点及端口，未知 Host 由默认站点拒绝。匹配后用 `proxy_set_header Host $http_host` 保留外部主机名和非默认端口，透传 Origin 与防伪头。
- [HTTPS 回源](https://nginx.org/en/docs/http/ngx_http_proxy_module.html)按站点固定后端，启用 `proxy_ssl_server_name on` 和 `proxy_ssl_verify on`。将 `proxy_ssl_name` 设为后端证书中的内部 DNS 名，用 `proxy_ssl_trusted_certificate` 指定受信 CA。禁止按外部 Host 拼接回源地址。
- 仅 File 上传路径按实际分片和普通表单大小设置 `client_max_body_size`、请求缓冲和超时，分片需容纳默认 8 MiB 及协议开销。保留 Range、If-Range，验证续传和部分下载。认证、会话与私有文件响应不启用代理缓存。
- 清空外部伪造的转发头。仅信任登记代理，验证 AuthServer 取得正确来源地址。公开站点只转发必需路径，内部 API、数据库、预览回源、Nacos、监测查询和 OTLP 不直接暴露。SSH 限来源、主机指纹和公钥，管理隧道只绑定个人电脑回环。托管 Runner 的出口地址可能变化，拟用最小权限防火墙接口按作业短时放行单一出口地址。结束立即撤销，独立定时任务回收过期规则。接入商不支持时使用已登记固定出口的受控转发端，禁止将管理口长期向全网开放。
- 公网 TLS、OIDC 签名与加密、Data Protection、跨服务追踪和 OTLP 使用分离的身份。签名与加密各用独立 PFX。AuthServer、IAM 网关、File 网关三套密钥环和保护证书相互隔离，只有同一服务的副本共享。统一使用 Nexus__DataProtection__ 前缀，禁止 Nacos 覆盖。
- 首次引导在主机安全生成随机密钥，已有值不得自动覆盖。私钥只读按服务挂载，密钥目录限属主访问。轮换先分发受信链，再更新使用方并回查，保留读取旧票据所需的历史材料。密钥和恢复口令分开保管。

## 发布权限

CI 仅获短期仓库权限和受限部署身份。部署账号通过强制命令提交受信版本号，服务器验证签名、环境、参数与操作白名单。禁止通用 shell、任意 Compose 路径、直接访问 Docker socket 和转发权限。需要隧道的运维身份单独管理。敏感值不得进入仓库、镜像、制品清单、命令行及日志。

首期仅向受邀可信账号开放，不开放公众注册或匿名上传。[File 资源权限已延期](../../file/authorization/changes/0002-defer.md)，不同账号之间不假设已有逐文件隔离。演示使用专用样本。
