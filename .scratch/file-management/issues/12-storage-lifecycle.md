Status: ready-for-agent
Blocked by: 11

# 12 多存储实例、平滑只读与统计

## 交付内容

实现存储实例、默认选择、连接测试、状态转换、统计与配置接口。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 3 · F03 · [联调场景](../../../docs/file/upload/design.md) 20 24

## 验收条件

- [ ] Integration Test　默认实例切换只影响新会话，历史版本仍从原实例读取。排空期间已有会话继续，转只读后禁止写，紧急停用后拒绝读写。
- [ ] Integration Test　备用实例可写时模拟默认实例缺失或不可写，普通上传和创建会话都返回明确错误，备用实例写入数保持为零。
- [ ] Integration Test　密钥加密保管且不得出现在查询、日志及错误中。已有内容的实例不能直接删除或改物理位置，容量和对象数量可复核。

## Comments
