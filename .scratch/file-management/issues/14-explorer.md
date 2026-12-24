Status: ready-for-agent
Blocked by: 13

# 14 资源管理器、目录浏览和文件详情

## 交付内容

接入 File Admin 四组菜单、默认首页、目录列表、详情、文件操作和回收站。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F02 F04 F06

## 验收条件

- [ ] Integration Test　浏览器集成验证上次目录恢复、返回、上一级、输入路径、列表及图标视图。全部文件按文件 ID 去重，副本独立显示。
- [ ] Integration Test　验证多选、快捷键、右键、拖拽及剪切、复制、关联、移除、删除与回收站恢复。检查版本和操作历史。
- [ ] Static Analysis　保持现有应用登录与同源调用，不依赖其他前端应用的内部实现。

## Comments
