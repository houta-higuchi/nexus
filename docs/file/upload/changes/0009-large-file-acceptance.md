# 0009 将大文件实传验收调整为 1 GiB

## 变更背景

用户确认真实传输测试使用 1 GiB 文件即可。需要区分实传样本大小和产品允许的单文件大小，避免后续回归生成或传输 10 GiB 文件。

## 变更内容

实传样本为 1 GiB（1,073,741,824 字节），按默认 8 MiB 分为 128 片。通过无大载荷的 Unit Test 验证 10 GiB 对应 1,280 片、分片编号范围和两种入口超限一字节的拒绝行为。

## 变更范围

更新[实施规格](../../../../.scratch/file-management/spec.md)、工单 [03](../../../../.scratch/file-management/issues/03-resumable.md)、[19](../../../../.scratch/file-management/issues/19-resilience.md)、[20](../../../../.scratch/file-management/issues/20-capacity.md)、[传输设计场景 21](../design.md)和[容量基准](../../organization/design.md)。

## 不涉及范围

不修改产品的 10 GiB 上限、默认分片大小、OpenAPI 契约、其他容量指标、代码和既有变更记录。

## 影响分析

阶段 1 和 5 共用场景 21 的实传规模。记录实传性能时注明 1 GiB 样本，10 GiB 的长度和分片边界验证无法证明相同规模的真实传输性能。无新增依赖。

## 最终实施结果

已按计划同步规格、三张工单、场景 21 和容量基准。Static Analysis 通过，核对 48 份 Markdown 的 238 处相对链接、目录结构、24 个场景编号、分片计算和 OpenAPI 大小约束。63 条工单验收条件均保留待执行状态。本次只调整文档，未执行传输或容量测试。
