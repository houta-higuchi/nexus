Status: ready-for-agent
Blocked by: 01

# 05: 独立索引机器读取文件

**What to build**

专用机器客户端取得 File 受众令牌，仅为 AI 索引用途读取获准版本。机器权限不能用于代用户查询。

指定文件问答 · 增量规格用户故事 5、8、19 · 验收 T10、R0

**责任模块**　IAM、File、Knowledge

**原工单关联**　AI 17、25。复用 IAM 授权 31 的机器身份与 42 的隔离场景。

**不涉及范围**　不开放共享知识库检索，不负责变更消息。

## 验收条件

- [x] Integration Test · 允许机器收录 V3 后可读取同版，未获准的 V4、错误受众或客户端均拒绝。审计主体为真实索引机器。
- [x] Integration Test · 机器可读而用户无权时，机器令牌不能用于问答、预览或下载。仅有问答许可也不能启动越权收录。
- [x] Integration Test · 撤销索引许可后即使令牌仍有效，下次访问不得取得名称、正文或下载地址。IAM 故障时不能使用旧许可。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments

2026-12-26　[机器授权](../../../docs/iam/authorization/changes/0150-index-machine.md)、[版本读取](../../../docs/file/authorization/changes/0008-index-machine.md)和 [Knowledge 客户端](../../../docs/ai/assistant/changes/0075-index-machine.md)记录实现和复验。开启 NEXUS_NODE_FILE_ACCESS=1 的真实隔离联调与原机器资格回归通过 2/2。核对 V3、未获准 V4、错误受众和客户端、角色混用、用途隔离、网关拦截、直调、审计、两次读取间撤权及 IAM 故障。Node 通过匿名管道连接各 TestServer，仅覆盖本票机器路径，不代表 T10 整体或生产网络验证。
