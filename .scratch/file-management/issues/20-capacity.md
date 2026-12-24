Status: ready-for-agent
Blocked by: 19

# 20 容量验证与五阶段验收汇总

## 交付内容

在可复现的隔离环境生成数据，记录机器资源、实例数、批次、并发数、原始命令和结果。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/design.md) · 阶段 5 · F01 F02 F03 F04 F05 F06 F07 F08 · [联调场景](../../../docs/file/upload/design.md) 18 21

## 验收条件

- [ ] Integration Test　覆盖千万级文件、百万文件单目录、五百万匹配归档、单文件 50 标签及每日新增十万文件基准。检查分页、重算恢复和数据正确性。
- [ ] Integration Test　覆盖 100 个并发上传客户端和 1 GiB 单文件实传（默认 128 片），记录吞吐、延迟、内存、事务时间和失败数。验证历史重算期间新文件仍可被独立处理。
- [ ] Static Analysis　汇总 F01～F08 及场景编号对应的实测证据，分列 1 GiB 实传结果和[工单 03](03-resumable.md) 的 10 GiB 无大载荷边界测试结果。明确未覆盖项，不将设计目标或缩小规模的结果记为全量达标。

## Comments
