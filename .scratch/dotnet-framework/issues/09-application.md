Status: ready-for-agent
Blocked by: 06, 07

# 09 应用服务、查询与输出映射

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q4、21、27–28、31、37 · [前置 06](06-contracts.md) · [前置 07](07-ef-registration.md)

## Nexus.Application 与只读、CRUD 服务

**现有入口**　NexusIamApplicationModule、Application/Registration、EfCoreApplicationRepository，结构工单 06 的 Mapperly 成果。

组合异步分页、白名单排序、投影与模块 Mapperly 注册。复用只读及 CRUD 实现，特殊写入必须走领域方法。核对 IAM 查询可迁移部分，保留不可等价替代的仓储并记录原因。

**验收示例**　按 Name 再按 Id 稳定分页，数据库只返回 DTO 所需列。

## 技术约束与不涉及范围

查询在工作单元内异步执行，返回具名 DTO。

**不涉及范围**　给 Application 加 EF 包、自动覆盖聚合或泄露敏感字段。

## 验收条件

- [ ] Unit Test 检查排序白名单、相同名称的稳定次序、空页和只读映射。
- [ ] Integration Test 实际执行数据库端查询与模块映射，验证只读服务无写操作且保留 IAM 并发更新。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
