Status: ready-for-agent
Blocked by: 03

# 04 请求幂等、会话找回与元数据修正

## 交付内容

实现首次创建快照、当前元数据和请求映射。统一普通上传及分片完成时的恢复流程。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 1 · F01 F02 · [联调场景](../../../docs/file/upload/design.md) 3 7 8 11 22 23

## 验收条件

- [ ] Integration Test　响应丢失后按 requestId 找回结果。合并结果登记或业务提交失败时，客户端重试完成不再传输已验证的内容。
- [ ] Integration Test　修改当前元数据后重放原请求，返回原会话且不覆盖修改值。用同一标识提交不同创建参数时拒绝。
- [ ] Unit Test　可控时钟覆盖 24 小时空闲、7 天会话和 30 天成功映射。取消和过期后旧标识可查终态且不能复活会话，新请求换标识。

## Comments
