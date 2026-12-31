# 0107 私有附件会话和任务（原 30）

## 变更背景

按[0105 批准范围](0105-remaining-approval.md)落实[私有附件 A](../remaining-review.md)。原附件演示缺少真实服务端接线。

## 变更内容与范围

按 [Attachment 清单](../attachment.json)装配独立的 Assistant 上传、复用、提问、历史、结果、取消、回放、预览与下载。由受控 Worker 处理原版、核验任务、证据和计量。到期隐藏并按专机许可回收。同步公开契约、运行说明和测试。

## 不涉及范围

不变更 IAM、File、前端、统计、普通问答授权、原工单或历史决定。不启用生产、混选、共享或入库。

## 影响分析

单租户独立 PostgreSQL 记录与独立身份。通过公开 File Access、Knowledge 和 Model 接入，不持久化用户令牌。操作默认关闭。按批准的公开边界验证 HTTP 输入、授权与 SSE 交付，任务恢复及回查、同版定位、到期与重试。独立测试不能代替真实跨服务联调。

## 最终实施结果

按[装配说明](../private-attachments.md)提供独立 HTTPS 用户站点、任务执行、内网机器回查和到期补扫，见[OpenAPI](../private-attachments.yaml)。登记三个源码文件、两份测试到部署清单，不改变已部署服务。复用 [0106](0106-40-statistics.md) 的公开传输、指定版本问答证据核验和位置计量，未增加依赖包。由同一个 UUID 标识 Run 和任务。每次任务只在执行期间解析一份 TXT，不复用共享解析或索引缓存。上传、Worker 和下载以摘要核对同版字节。撤权、取消、到期或授权不明后禁止新增交付，清理保留必要的防重与位置记录。

- Build Verification 使用 Node 24.19.0 和 pnpm 10.33.4，在 nodejs 离线冻结安装，执行 `pnpm --filter @nexus/ai-api build`。工程引用补建受影响依赖。
- Static Analysis 执行 `pnpm check:deps`、两个受影响包 assistant-core 和 ai-api 的 typecheck、仓库根目录 `./deploy/nexus plan`。核对站点清单九条路由与独立回查、OpenAPI 的 42 处内部引用、文档路径与链接。
- Unit Test / Integration Test 使用隔离 PostgreSQL 16，两个数据库变量 PRIVATE_ATTACHMENT_DB、FILE_JOBS_TEST_URL 指向同一专用空库。在 nodejs 顺序执行以下命令。

```sh
node --test --test-concurrency=1 modules/assistant/core/test/{attachments,disclosure,excerpt,file-answer}.test.mjs services/ai-api/test/{private-attachments,statistics,file-job-verify}.test.mjs packages/file-access/test/scopes.test.mjs
```

32 项全部通过，无跳过。覆盖两人隔离、重复请求、同版复用、租约接管、读取中断重试、取消、重排和模型撤权、交付前复核、回查实参、到期隐藏和专机清理补扫。本次宿主测试在公开 HTTP 边界注入受控响应和模型，真实 SSO、网关、IAM、File、桌面和小屏联调仍为 BLOCKED。原工单的三项勾选保持不变。
