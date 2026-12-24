Status: ready-for-agent
Blocked by: 07

# 08 两级标签、生命周期与上传校验

## 交付内容

建立标签、子标签、文件标签关联及管理接口。接入会话创建与最终提交校验。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/design.md) · 阶段 2 · F01 F05 · [联调场景](../../../docs/file/upload/design.md) 6 14

## 验收条件

- [ ] Unit Test　一级名称不区分大小写，子标签值区分大小写。普通标签不能带值，分类必须带值。保留含分隔符的原值。
- [ ] Integration Test　并发创建同一子标签只保存一条。数据库拒绝跨分类引用及重复普通标签。停用后不新增关联，已使用的标签不能删除。
- [ ] Integration Test　缺少一级标签时拒绝创建会话。传输期间目录或标签失效时，修正元数据后继续提交。

## Comments
