Status: ready-for-agent
Blocked by: 09

# 10 普通标签合并与批量任务控制

## 交付内容

实现普通标签合并、批量文件与目录操作和任务控制接口。管理端页面留到阶段四。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/design.md) · 阶段 2 · F04 F05 F07

## 验收条件

- [ ] Integration Test　同一条启用或停用规则同时引用源、目标标签时拒绝整次合并，返回冲突清单，无部分写入。
- [ ] Integration Test　正常合并去重、更新文件与规则修订并触发重算，完成后停用源标签。并发修改不能导致过期结果写回。
- [ ] Integration Test　验证批量操作分页、失败明细、暂停后恢复与重试。取消支持取消的任务时，保留已成功提交的批次。

## Comments
