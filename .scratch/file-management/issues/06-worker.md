Status: ready-for-agent
Blocked by: 05

# 06 持久化任务、分组调度与租约恢复

## 交付内容

接入独立 Worker、Nacos 启动快照、持久化任务表与异步上传完成。支持按部署选择运行的任务组。

[实施规格](../spec.md) · [对应设计](../../../docs/file/architecture.md) · 阶段 2 · F01 F07 · [联调场景](../../../docs/file/upload/design.md) 9 13 18

## 验收条件

- [ ] Unit Test　验证默认重试间隔为 10 秒、30 秒、2 分钟、10 分钟、30 分钟。业务冲突不反复重试，提交失败等待客户端重试。
- [ ] Integration Test　两个实例同时领取，只有有效租约持有者可提交。宕机后接管，旧执行者不能覆盖结果。并发完成请求只启动一次合并。
- [ ] Integration Test　按实例验证七组并发及配置隔离。历史重算占满其分组时，单文件归档仍可领取。重启后能继续未完成的持久化任务。

## Comments
