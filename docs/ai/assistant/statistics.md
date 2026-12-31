# 受控目录超温统计

[批准范围 B](remaining-review.md)仅限单租户隔离宿主、本人当前获准的库、两个受控目录和合成 CSV。参见 [Assistant 入口](statistics.yaml)、[清单](statistics.json)、[IAM 逐跳授权](../../iam/authorization/assistant-scopes.md)、[File 内部契约](../../file/authorization/assistant-scopes.yaml)与[统计口径](../knowledge/design.md#合成稳定清单与全量统计)。

## 启用

默认入口、个人会话、指定文件问答和原合成统计均不注册此路由。独立发布者按当前应用修订发布完整模块，核对覆盖与既有角色影响，分别启用所需操作，绑定可信上游、机器身份与执行器。发布本身不授予访问权。按 [File 隔离配置](../../file/authorization/assistant-scopes.md)授予用户和统计专机各自的版本许可。索引与问答许可不能用于统计。

在独立 Testing 进程从 `@nexus/ai-api` 调用 `await createStatisticsApp(options)`，仅监听获准的回环地址。缺少 HTTPS 证书时启动失败，非 HTTPS 请求不能使用凭据。凭据仅由受保护配置注入，不进入浏览器、记录或代码库。

| options 键 | 受信值 |
| --- | --- |
| config | authority、issuer、file 分别为 IAM、颁发方与 File 的 HTTPS 根地址。sourceRevision、targetRevision 为发布后的 Assistant、File 完整目录修订字符串 |
| site | 仅限 Statistics.Temperature、Resolve、Compute、Deliver 的站点执行器凭据 |
| online | credential 为独立签发执行器凭据，clientId、secret 为具有 File 受众的统计专机配置 |
| https | key、cert 为本站证书对应的 Buffer |
| audit | 必填受信[交付审计](private-attachments.md#交付审计)接收函数，缺失拒绝启动，写入失败后站点拒绝后续业务调用 |
| resolve | 宿主注入的异步来源查询，按 actorId、baseId、AbortSignal 读取当前获准的合成库配置。返回 scopeId、sourceRevision 与有序的两个不同 directoryIds，失权返回 null，依赖故障抛异常。受信配置须绑定本租户、助手、场景和本人，与 File 的配置完全一致 |

浏览器通过网关同源 POST，正文为空。无客户端来源规则、翻页、下载或重试参数。服务直调不依赖网关代判。每次重新决策均核对主体、操作、修订、本人范围、强制条件和独立完整的字段分配。Compute 需设备筛选及温度、覆盖、观察值和超温结果聚合，Deliver 单独核对展示。未支持的分配不交付。

## 一次统计

1. 通过 Temperature、Resolve 与 Compute 后，Knowledge 根据获准来源向 File 发起一次 Freeze。每次用户请求生成新的 requestId，固定清单标识只在本次请求中使用。
2. 每次翻页、逐版读取和交付前核对本人、库与来源修订，向 File 请求 Check。每次委派都重新取得机器令牌、唯一调用号和短证明。按 File 第一页起的连续偏移量核对同一清单、文件 ID 升序与去重、总数、每份命中目录数和结束标记。
3. 每次只将一份同版两列 CSV 和固定规则阈值交给请求内的受限线程解析、计数。单进程至多两个解析线程，繁忙或线程故障时停止交付。线程不继承环境变量，不持有服务身份，断连和截止时终止。返回计数或文件状态后清零输入并释放线程。缺页、错序、重复或结束异常只报告已核验页。列不符或关键读数缺失计作整份失败。交付前复核 Deliver 及整份清单，过期返回 409，不拼接新清单。任一失权、凭据或依赖故障停止交付，跨请求不保留输入或中间结果。
4. 站点在响应结束或断连时记录 JSON 审计，区分完整、部分、拒绝、失败和断连。按服务端请求关联号、操作、主体、最近 IAM 决策号、最近 File 调用号、清单和状态核对。仅记录已取得的标识，不记录正文、计数和凭据。通过独立 audit 接收端持久化，禁止送入普通日志或指标。回退时先停止挂载统计站点和网关入口，再撤销绑定与许可，保留 File 到期补扫、审计与防重。

[客户端协议测试](changes/0106-40-statistics.md)与[真实 SSO、IAM、File 和 Assistant 的隔离联调](changes/0109-40-real.md)分别记录。此专项不开放企业资料或生产使用。
