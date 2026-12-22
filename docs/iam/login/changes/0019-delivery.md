# 0019 空环境交付回归

## 背景

工单 17 需要从空库验证首期交付。工单 13 已记录注册弹窗过渡时两个关闭按钮同时匹配的失败。

## 内容与范围

通过 Playwright、网关公开接口和审计查询验证初始化、授权与失效链路，补充[部署指南](../deployment.md)并执行构建、类型与边界检查。

## 不涉及范围

不变更架构、业务规则、部署拓扑或引入新模块依赖。不迁移实际业务数据库。

## 影响分析

仅影响 IAM 回归测试与文档。浏览器夹具默认仍创建 reader，交付用例关闭该步骤，管理员全程通过真实网页和同源网关写入。测试依赖隔离的容器、Chrome 和三个前端产物。

## 最终实施结果

- 首次运行 DeliveryTests 时，预置 reader 造成初始人数为 2，预期仅 1。关闭额外种子后，admin 真实改密、绑定 TOTP、创建普通用户、创建两个角色和分配角色均成功。首页展示姓名 Alice，已修正原先按登录名 alice 查询的断言。
- 一次浏览器退出后导航到 File 登录页，等待门户超时。交付用例改用既有通知失败夹具，通过浏览器直接提交 File 登出并检查两个上下文的实时状态。FileSsoTests 独立覆盖退出按钮、门户跳转、网关副本与通知重放。DeliveryTests 单独复验通过，真实审计查询包含改密、绑定、登录、创建用户、创建角色、分配角色、登出和停用事件，未回显初始密码、新密码、用户密码、TOTP 密钥、恢复码和客户端密钥。
- 注册测试首轮筛选运行未复现工单 13 的间歇失败。按密钥提示匹配弹窗，等待新增客户端弹窗隐藏，再关闭密钥弹窗，验证密钥节点移除，刷新后仍不可见。
- 在 apps/sso、apps/iam-admin、apps/file-admin 各自目录执行 `corepack pnpm install`、`corepack pnpm typecheck`、`corepack pnpm build` 均通过，管理端 Vite stub 均存在。
- 在 aspnet-core 设置 DOTNET_PROCESSOR_COUNT=2，执行 `dotnet build Nexus.slnx` 零警告零错误。检查项目引用和源码，WebGateway 仅引用 Nexus.Bff，网关、框架和 File 前端无 IAM 内部实现引用。检查宿主配置与证书注入、`docker compose config -q`、`dotnet dev-certs https --check` 和文档相对链接均通过。
- 前两轮全量测试因上述姓名断言、退出导航问题中止。修正后设置 DOTNET_PROCESSOR_COUNT=2、NEXUS_BROWSER=1 和 Logging__LogLevel__Default=Warning，在 aspnet-core 执行 `dotnet test Nexus.slnx --logger 'console;verbosity=normal' -- xunit.parallelizeTestCollections=false`，47 项全部通过，失败 0，跳过 0，含 15 项浏览器测试。
