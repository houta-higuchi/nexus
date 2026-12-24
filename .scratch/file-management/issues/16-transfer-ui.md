Status: ready-for-agent
Blocked by: 14

# 16 文件夹上传与传输列表

## 交付内容

接入单文件、文件夹和批量上传，展示传输列表及可恢复的提交失败。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F01 F02 F06 · [联调场景](../../../docs/file/upload/design.md) 8 14 15 19 23

## 验收条件

- [ ] Integration Test　保留多层相对路径和统一标签，按文件使用独立请求标识。只重试失败文件，已完成文件不重复创建。
- [ ] Integration Test　暂停、继续、取消、重新选择原文件、浏览器重启和元数据修正均能按会话状态处理。上传结束后能定位文件。
- [ ] Integration Test　区分已提交与正在异步合并。版本冲突由用户确认基础版本，重试不传重复正文。

## Comments
