Status: ready-for-agent
Blocked by: 18

# 19 双存储、多实例与故障恢复回归

## 交付内容

在隔离环境按场景编号记录输入、故障注入、预期和实际结果，串联 API、Worker、数据库及管理端。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 5 · F01 F02 F03 F04 F05 F06 F07 F08 · [联调场景](../../../docs/file/upload/design.md) 1～24

## 验收条件

- [ ] Integration Test　逐项执行传输设计的全部 24 个场景，分别标注磁盘、S3 及涉及的客户端。场景 21 实传 1 GiB（默认 128 片），另重跑[工单 03](03-resumable.md) 的 10 GiB 无大载荷 Unit Test。不得以文档校验替代运行结果。
- [ ] Integration Test　多实例下交错执行规则修订、Worker 宕机、客户端重试、任务取消和清理，核查无重复版本、丢失来源或失效引用。
- [ ] Build Verification　验证 .NET 解决方案及受影响前端构建，记录宿主启动与迁移回归。
- [ ] Static Analysis　重跑项目依赖、控制器与 OpenAPI 一致性检查。

## Comments
