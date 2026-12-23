Status: ready-for-agent
Blocked by: 02

# 04 整理控制器、过滤器和特性

按[实施计划](../spec.md)的共同要求执行。按业务整理显式控制器，将 IamPermissionAttribute 从 AdminFilter 中分离。核对普通控制器的契约实现与注入，按协议需要归类请求、响应和绑定器。

## 不涉及范围

重排认证、授权、拒绝审计、事务或异常转换顺序，修改对外路由。

## 验收条件

- [x] Static Analysis 对比远程操作清单、方法、路由及参数绑定，确认没有新增公开本地接口。
- [x] Integration Test 验证普通控制器解析，覆盖成功、未认证、越权、业务冲突和失败回滚，检查状态码与审计次数。

## Comments

- 已实施并验证，详见[变更记录 0030](../../../docs/iam/login/changes/0030-structure-http.md)。五个控制器按业务归档，权限特性独立成文件。23 个远程操作、参数绑定与权限标记均与基线一致，四组本地契约未暴露。
- `dotnet build Nexus.slnx --no-restore` 通过，0 警告、0 错误。按记录中的筛选条件运行 24 项架构和 HTTP 测试，0 失败、0 跳过。新增原密码回滚验证，按审计 API 核对拒绝和成功次数。全量回归留给工单 10。
