Status: ready-for-agent
Blocked by: 15, 16, 17

# 18 归档、存储和任务管理页面

## 交付内容

接入标签、目录配置、归档异常、存储配置与统计、后台任务和文件操作日志，完成前端回归。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F03 F05 F06 F07 F08

## 验收条件

- [ ] Integration Test　浏览器操作覆盖规则启停、冲突清单、归档异常和存储状态，存储编辑不回显原始密钥。
- [ ] Integration Test　按类型、时间和状态查询任务，验证进度、异常明细、失败重试、暂停恢复和取消。传输列表与系统任务分开。
- [ ] Build Verification　File Admin 构建通过，菜单和路由均可装配。
- [ ] Static Analysis　File Admin 类型检查及应用目录边界检查通过。

## Comments
