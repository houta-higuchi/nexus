Status: ready-for-agent
Blocked by: 05

# 06 通用分页契约与参数校验

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q27、29–30、32、47 · [前置 05](05-domain.md)

## Nexus.Application.Contracts

**现有入口**　Application.Contracts/Pagination/PageResultDto.cs，Application/Pagination/PageLimits.cs，UserAppService。

在 Nexus.Application.Contracts 提供新查询输入、分页结果及校验。旧接口通过适配复用规则，不改 HTTP 与公开 DTO。固定页大小和业务上限继续由模块设置。

**验收示例**　page=1、pageSize=20 输出 total 和 items。

## 技术约束与不涉及范围

新输入独立于 EF Core，旧有查询参数与结果类型仍可用。

**不涉及范围**　改造旧 HTTP 参数名、调整历史页大小。

## 验收条件

- [ ] Unit Test 覆盖缺省、0、101、极大页码溢出及排序非法输入。
- [ ] Integration Test 对比用户、应用和历史接口返回形状及错误状态，并验证直接调用校验。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
