Status: ready-for-agent
Blocked by: 12

# 13 共享内容、回收站及历史保留

## 交付内容

落实内容去重、临时文件清理、回收站、操作历史和延迟回收。阶段一创建的文件应兼容最终模型。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/domain-model.md) · 阶段 3 · F02 F03 F08 · [联调场景](../../../docs/file/upload/design.md) 5 10 11 22

## 验收条件

- [ ] Integration Test　并发上传相同内容，同一实例保留一份有效 Blob 和独立文件。回收站内历史版本仍保护 Blob，恢复会重新归档。
- [ ] Integration Test　最后引用消失后等待 24 小时。再次引用取消待清理，实际删除时禁止新引用，失败可重试。残留分片清理不误删共享内容。
- [ ] Unit Test　可控时钟覆盖回收站 30 天、任务明细 90 天、永久删除后历史 180 天。未变化的重算不产生业务变更日志。

## Comments
