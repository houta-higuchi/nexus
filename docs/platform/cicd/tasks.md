# 实施任务与自动化验收

[方案入口](requirements.md) · [变更记录](changes/0001-design.md)

**状态**　[T01 本地全仓部署计划](changes/0007-inventory.md)已通过本地验证。工单 02 已通过本地验证。按[GitHub 工单进度](https://github.com/houta-higuchi/nexus/issues/16)区分已验证、部分实现和外部条件。表中其他条件为后续验收目标。每项实施前建立对应变更记录，重要边界变化单独评审。

笔记本只承担开发和功能验收。安装、启动及交付证据来自已购 A、B 的同一次首次部署和后续更新。故障分支按功能分别验证，无需额外搭建双机环境。

## 第一阶段　获得可信制品和可重建主机

| 任务 | 依赖 | 对应需求 | 自动验收条件 |
| --- | --- | --- | --- |
| T01 组件与节点清单，CLI 骨架 | 无 | R04、R09、R11、R12 | Static Analysis 比对项目入口与部署登记，按节点生成软件安装计划，校验路径、依赖图、端口、存储和密钥引用。Unit Test 拒绝未分类工程、缺失网关实例、环、未知服务、跨机本地卷及非法命令 |
| T02 增量分析与分级 CI | T01 | R03、R04、R11 | Unit Test 覆盖新增未登记工程、删除、重命名、共享库、文档和上次发布失败。Build Verification 从干净检出构建三个前端及 .NET。Integration Test 验证缺少必测用例会阻断放行 |
| T03 镜像、静态制品与签名清单 | T02 | R04 | Build Verification 核对六种 Linux 镜像和三个 dist。Integration Test 验证私有拉取、离线传输、摘要错误拒绝、旧制品复用和归档越界拒绝 |
| T04 自动安装服务器软件与受限远程操作 | T01 | R01、R02、R04、R12 | Integration Test 核对系统、磁盘和路由。在已购 A、B 首次部署时核对安装报告、缺包补齐和兼容版本复用。用功能夹具验证中断重试、校验失败和冲突阻断。重复运行后密钥和卷保持一致。错误主机指纹、越权命令及非必要外部端口访问均被拒绝 |

## 第二阶段　跑通真实业务与监测

| 任务 | 依赖 | 对应需求 | 自动验收条件 |
| --- | --- | --- | --- |
| T05 数据库、缓存与 Nacos | T04 | R05、R08 | Integration Test 从 B 经私网访问 A，验证双库隔离、Redis 权限、Derby 持久化、内部 TLS、配置读写身份、错误凭据和配置版本冲突 |
| T06 补齐 AuthServer 与两站 Nacos 装配 | T02、T05 | R05 | Static Analysis 检查模块依赖、敏感键和浏览器制品。Integration Test 验证六个服务配置来源、启动失败、重启生效、回退和控制台漂移保护 |
| T07 部署 SigNoz 并补齐 Worker 与主机观测 | T03、T04 | R07 | Integration Test 验证三类信号、六个服务、A 和 B 的主机数据与跨机采集、跨服务链路、15/7/3 天配置、哨兵脱敏、采集故障与恢复、故障通知。拒绝错误身份和环境 |
| T08 三站入口、首次迁移与站点装配 | T03、T05、T06、T07 | R02、R03、R08 | Build Verification 使用目标镜像执行 `nginx -t`。Integration Test 验证未知 Host 被拒、非默认端口保留、证书名不匹配时拒绝回源、错误配置不替换旧版，以及 IAM 与 File 重跑、旧密码密钥保留、首次改密、内部 HTTPS 和三站 Cookie 隔离。IP 模式单列验证，不豁免原断言 |

## 第三阶段　启用 staging 自动发布

| 任务 | 依赖 | 对应需求 | 自动验收条件 |
| --- | --- | --- | --- |
| T10 发布编排、验证与回退 | T07、T08 | R03、R04、R06 | Integration Test 在功能夹具中注入并发发布、SSH 中断、静态切换、错误配置、镜像不可达、部分迁移和业务验收失败。证明旧版可用或保持维护，历史数据不被自动覆盖 |
| T11 隔离环境同机多副本验证 | T10 | R09 | Integration Test 同站点双网关续期与退出、Nginx 多上游被动避障、发布工具主动摘除与恢复、双 API 分流、双 Worker 争抢及接管、配置版本一致、兼容滚动与故障回退。AuthServer 扩容前另验全局限流 |
| T12 全栈资源与交付验收 | T10、T11 | R01、R03、R07、R11、R12 | Integration Test 复核已购双机一次触发的全仓首发结果和重启后服务自动恢复情况。在目标双机按[容量门槛](cost.md)分别输出 24 小时样本、磁盘增长预测、业务结果和预算。Build Verification 核对逐机安装报告、三站、六个常驻业务实例、两库迁移结果及基础服务，增量更新后再次核对完整清单与实际版本 |
| T13 域名切换与公网验收 | T12、完成接入商要求 | R02、R03 | Integration Test 从外部验证 DNS、证书、固定跳转、回调和回访、统一退出、上传下载、Worker、File 分片与 Range 下载、Certbot 续签后 Nginx 实际证书切换、续签失败告警及管理端口不可达。未开通公网前只报告私有环境结果 |

### T13　nekopang.site 域名切换

[域名切换规格](domain-spec.md)的实施项归入[父工单 #17](https://github.com/houta-higuchi/nexus/issues/17)。进度和直接依赖以 GitHub 为准。只读预检与隔离验证可以提前进行，不能代替实际开放条件。

| 工单 | 用户故事 | 验收重点 |
| --- | --- | --- |
| [#301 DNS 与开放条件预检](https://github.com/houta-higuchi/nexus/issues/301) | 1–2、18、23 | 四个主机名的解析差异和接入缺项可追溯，预检不改变现状 |
| [#302 四域名 HTTPS 入口](https://github.com/houta-higuchi/nexus/issues/302) | 3–6、18、20 | 隔离环境中根域固定跳转、三站分流，错误请求不进入业务上游 |
| [#303 统一登录与退出](https://github.com/houta-higuchi/nexus/issues/303) | 5、7–14、18 | 原账号深链登录、免登、撤权与两站退出生效 |
| [#304 文件传输与历史版本](https://github.com/houta-higuchi/nexus/issues/304) | 15–18 | 历史版本摘要、补传、范围下载和缩略图结果正确 |
| [#305 证书续签与失败保护](https://github.com/houta-higuchi/nexus/issues/305) | 4、6、19–20 | 四个主机名可读回新证书，失败时保留有效版本并告警 |
| [#306 staging 发布检查](https://github.com/houta-higuchi/nexus/issues/306) | 4–6、21、23 | 发布和恢复均按当前模式核对站点、版本和回执 |
| [#307 切换失败与私有回切](https://github.com/houta-higuchi/nexus/issues/307) | 7、13、15、20–23 | 故障后成组恢复私有入口，原账号可用且文件内容不变 |
| [#308 发布后公网复验](https://github.com/houta-higuchi/nexus/issues/308) | 1–23 | 首次外网验收后的下一次获准发布仍可完成公网业务流程 |

实际切换沿用 [#278 容量验收](https://github.com/houta-higuchi/nexus/issues/278) → [#279 域名和证书切换](https://github.com/houta-higuchi/nexus/issues/279) → [#280 外网业务验收](https://github.com/houta-higuchi/nexus/issues/280)。执行前重新核对 DNS 管理权、备案、腾讯云接入及当次授权。分别保留隔离验证、首次外网验收和发布后复验的证据。

## 扩容阶段　按条件启用

| 任务 | 依赖 | 对应需求 | 自动验收条件 |
| --- | --- | --- | --- |
| T14 第三台接入与迁移 | T04、候选节点、容量不足报告或横向演练需求 | R01、R09 | Integration Test 验证私网路由、TLS、跨机追踪与回切。迁移已有中间件须验证停写、历史数据和回切。新拓扑重跑 T12 |
| T15 第二应用节点与专用节点 | T14、第二台应用机 | R09 | Integration Test 证明请求到达不同节点、摘掉一个副本后健康副本继续服务、共享密钥及限流有效。File 未完成 T16 时固定在原机 |
| T16 云存储接入与 File 跨机扩展 | T14、隔离云桶、两个业务节点 | R08、R09 | Integration Test 覆盖旧盘排空、历史搬迁、交替分片、异机合并、故障接管、摘要一致和受控回退 |
| T17 K3s 迁移验证 | T15、编排评审 | R09 | Build Verification 比较原清单与渲染结果。Integration Test 验证服务路由、故障重调度、单次迁移、配置一致和切回 Compose |

## 证据与阻塞处理

每次保留提交、发布 ID、节点规格、命令退出码、预期和实际用例、失败与跳过列表和脱敏报告。四类验证仅使用 Unit Test、Integration Test、Static Analysis、Build Verification。浏览器、部署、故障注入和资源测量归入 Integration Test。必要条件缺少可执行工程或目标环境时登记 BLOCKED。四类检查无法表达的必需验收返回 needs_input。费用资格、购买、备案和高风险操作授权属于外部前提，不能代替自动测试。

本次 R10 的文档交付只检查目录、链接、决策映射、费用计算和图纸结构。实施时按[仓库规范](../../../AGENTS.md)和各栈规范补齐证据。
