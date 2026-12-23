Status: ready-for-agent
Blocked by: 09

# 10 启用架构约束并完成全量回归

按[实施计划](../spec.md)的共同要求执行。扩展现有 ArchitectureTests，路径检查与 C# 语义检查分开。逐批启用新规则，保留已有依赖、服务解析和 API 隔离检查。同步测试说明。

## 不涉及范围

将人工判断的业务职责强制编码为文件名规则、通过跳过测试消除失败。

## 验收条件

- [ ] Unit Test 为文件名、公开类型数量、目录、命名空间、特殊协议及生成文件准备正反例。Static Analysis 检查所有在范围内的项目和 ABP 模块依赖。
- [ ] Build Verification 全量构建。按工程 README 执行含浏览器的 Integration Test，记录失败和跳过数，必需场景不得跳过。

## Comments
