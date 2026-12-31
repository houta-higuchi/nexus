# Vben 业务页面开发指南

先按应用确认框架。[开发规则](../AGENTS.md)适用于使用 Vben 的应用，当前为 [IAM Admin](../iam-admin/README.MD)、[File Admin](../file-admin/README.MD) 和 [AI Admin](../ai-admin/README.md)。SSO 及其他非 Vben 应用沿用自身约定。新业务页遵循本指南，存量页随功能逐步迁移。

| 要做什么 | 从哪里开始 |
| --- | --- |
| 新建页面、调整字段或列、判断是否拆分组件 | [页面与配置约定](coding-conventions.md) |
| 接入服务端分页、处理并发查询和写入后刷新 | [Grid 使用条件](coding-conventions.md)与[用户管理示例](examples/user-management.md) |
| 独立查询、回填、校验、组合弹窗、处理异步操作 | [useForm 与 useModal](form-and-modal.md) |
| 修改用户保存流程、处理角色加载失败 | [实际页面](../iam-admin/src/views/users/index.vue)与[用户 API](../iam-admin/src/api/user/index.ts) |

IAM Admin 和 File Admin 从各自的 `#/hooks` 导出相同的表单和弹窗契约，复用本地适配器与 Vben 副本，独立安装和构建。File 通过[文件名编辑测试宿主](../file-admin/tests/EditorHost.vue)验证组合交互，未迁移业务页。

## 运行验证

AI Admin 使用私有 Vben 子集，尚未导出上述表单钩子。独立编辑组件与管理端验证命令见 [AI Admin 说明](../ai-admin/README.md)。先按该说明构建 AI API。

按[环境说明](../README.md)准备 Node 24、pnpm 10.33.4 和本机 Chrome。可用 `CHROME_PATH` 指定兼容浏览器的可执行文件。在每个受影响的应用根目录（`apps/iam-admin` 或 `apps/file-admin`）执行以下命令。

```sh
corepack pnpm install --frozen-lockfile
corepack pnpm test
corepack pnpm typecheck
corepack pnpm build
```

两端测试通过 Vite 启动本地页面并验证表单和弹窗。IAM 还通过[用户管理测试](../iam-admin/tests/users.test.mjs)拦截 BFF 和 IAM HTTP 请求，控制响应顺序，检查 Grid 的查询参数、写入字段、请求次数和页面结果。测试无需启动网关或后端。真实登录方式见[前端说明](../README.md)。
