Status: ready-for-agent
Blocked by: 02

# 04 整理控制器、过滤器和特性

按[实施计划](../spec.md)的共同要求执行。按业务整理显式控制器，将 IamPermissionAttribute 从 AdminFilter 中分离。核对普通控制器的契约实现与注入，按协议需要归类请求、响应和绑定器。

## 不涉及范围

重排认证、授权、拒绝审计、事务或异常转换顺序，修改对外路由。

## 验收条件

- [ ] Static Analysis 对比远程操作清单、方法、路由及参数绑定，确认没有新增公开本地接口。
- [ ] Integration Test 验证普通控制器解析，覆盖成功、未认证、越权、业务冲突和失败回滚，检查状态码与审计次数。

## Comments
