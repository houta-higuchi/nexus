Status: ready-for-agent
Blocked by: 13

# 18 独立 Product 与 Category 开发体验验收

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q3、6、17、21、31、36–37、77 · [前置 13](13-http-api.md)

## framework/test 内的隔离样例

**现有入口**　framework/test 下的示例测试、Nexus.slnx，目标开发体验片段。

在隔离测试项目中创建 Product 和 Category、独立 DbContext 与测试宿主。验证标准路径和一个专用仓储扩展，列出新增文件与声明。用编译通过的片段更新快速入门。

**验收示例**　一处 DbSet 后注入 IRepository<Product, Guid>，Category 只读。

## 技术约束与不涉及范围

样例使用公开入口，不读取 IAM 内部实现。

**不涉及范围**　正式商品业务、生产种子、生产迁移或常驻部署。

## 验收条件

- [ ] Static Analysis 标准路径无手写管道、仓储接口实现或注册、逐项映射注册、通用分页和 CRUD 转发控制器。
- [ ] Integration Test 从空库迁移后通过 HTTP 验证 CRUD、过滤分页、权限、只读无写路由、软删除及审计，专用仓储可单独解析。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
