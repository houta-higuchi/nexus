Status: ready-for-agent
Blocked by: 06

# 07 虚拟目录树、文件关联和独立副本

## 交付内容

实现父子目录、目录操作、文件和关联来源，补充目录及复制接口契约。

[实施规格](../spec.md) · [对应设计](../../../docs/file/organization/domain-model.md) · 阶段 2 · F02 F04

## 验收条件

- [ ] Unit Test　根级及同级目录名称区分大小写，禁止完全重名和目录环。文件允许同名。
- [ ] Integration Test　同一位置手动来源和两个规则来源只展示一行。并发解除和追加来源不产生孤立关联。最后一个来源解除后文件保留。
- [ ] Integration Test　复制只带当前内容、描述及扩展属性，从 V1 开始，默认不复制标签。剪切移动手动来源。删除目录保留文件及版本。

## Comments
