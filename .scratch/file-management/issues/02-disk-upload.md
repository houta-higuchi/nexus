Status: ready-for-agent
Blocked by: 01

# 02 磁盘普通上传与初始文件版本

## 交付内容

建立存储实例、文件、版本、Blob 和单分片会话。先实现普通上传及归档工作登记，阶段二接入执行器。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 1 · F01 F02 F03 · [联调场景](../../../docs/file/upload/design.md) 1

## 验收条件

- [ ] Integration Test　上传联调客户端无凭证提交文件后可得到文件 ID 和 V1，归档任务与文件同事务登记。联调开关不改变其他入口。
- [ ] Integration Test　两次独立同名上传保留两个文件。请求失败时不存在半提交的文件或版本。
- [ ] Static Analysis　存储写入使用有界缓冲区，HTTP 类型留在控制器，物理写入不占用数据库长事务。

## Comments
