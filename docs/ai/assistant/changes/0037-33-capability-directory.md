# 0037 工单 33 AI Admin 能力目录

## 变更背景

基线 `f79ec46`。[工单 09](0013-09-device-query.md)已有合成设备部署和执行入口。[工单 33](../../../../.scratch/ai-assistant/issues/33-capability-directory.md)需要管理员从独立入口区分定义、开放策略和实例可用性，对应 T17、T19 的只读部分。

## 变更内容

给进程内 Local 目录补充登记和实例健康视图，接入 NestJS 管理入口和独立 AI Admin。沿用[已确认的入口](0002-spec.md)。

- Integration Test 通过 AI Admin 登录、浏览器页面和直接 HTTP 请求验证合成管理员与普通用户隔离、目录字段、状态原因、凭据不回显。不能证明生产 IAM 准入。
- Integration Test 通过部署入口和同一目录的管理查询、工具发现及调用验证重放、冲突和失联。受控时钟不覆盖分布式部署。
- Build Verification、Static Analysis 检查前后端构建、类型、依赖方向及文档链接。

## 变更范围

仅 Tool、AI API 管理入口、独立 apps/ai-admin、相关测试、依赖清单、接口契约、运行文档、本工单和本记录。

## 不涉及范围

不修改 IAM、助手登录或已有管理端。不开放用户资料、工作流、正式发布与回滚、HTTP 工具或真实业务数据。

## 影响分析

AI API 装配已有 @nexus/tool-core 公开入口。独立 Vue 应用使用私有 Vben Admin v5.7.0 页面组件与主题、Ant Design Vue、Vite、TypeScript、Playwright Core，跨栈只经 HTTP。开发登录仅在显式启动的回环测试环境提供，默认宿主不开管理接口。

## 最终实施结果

[Tool](../../../../nodejs/modules/tool/core/src/catalog.ts)沿用工单 09 的定义结构比较，保留版本与策略。增加最近登记时间、助手范围和宿主健康检查。同进程每版本为 0 或 1 个健康实例，默认本机实现可用。检查异常和失联都阻止发现及已有声明的后续调用。只允许读取[目录契约](../../tool/openapi.yaml)列明的展示字段。

[独立 AI Admin](../../../../apps/ai-admin/README.md)使用私有 Vben Page 和默认主题、Ant Design Vue。聚合快照无分页总数，使用状态筛选与响应式卡片。只复制上游组件所需源码和许可，不使用其他管理端的运行依赖或 stub。

按[工单复现命令](../../../../.scratch/ai-assistant/issues/33-capability-directory.md)执行。Node.js 24.19.0 与 pnpm 10.33.4，冻结安装、独立构建、依赖方向和类型检查通过。工具及宿主测试 25 项通过。

- 管理宿主入口最初缺失。加入 NestJS 守卫与用例读取权限后，无令牌 401、无准入或读取权限 403、身份服务异常 503。
- 最初只返回标识与版本。增加目录投影后，重放更新登记时间，冲突不覆盖，两个授权用户的同一助手仅显示一次。测试凭据、描述和授权主体未回显。
- 最初失联仍可见可调用状态。统一健康检查后，失联保留绑定，恢复后可查询设备。
- 浏览器首次登录因代理改写 Host 被拒。保留 Host 后 Chrome 通过隔离登录、退出、普通用户页面与直接 API 拒绝。部署合成工具后实测筛选 3 个已登记、2 个已开放、1 个可调用，375 像素宽无横向溢出。

真实 IAM 登录 **BLOCKED**，缺少 AI Admin 应用注册、站点与凭据。仅在回环 BFF 上验证合成会话。没有触及真实 IAM、任意用户资料、正式发布或分布式路由。

前端冻结安装、Chrome 集成测试、类型检查及 Vite 生产构建通过。pnpm 跳过 core-js 安装脚本。Markdown 相对链接和 OpenAPI YAML 解析已核对。
