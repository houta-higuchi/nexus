Status: ready-for-agent
Blocked by: 04

# 05 追加版本、历史恢复与范围下载

## 交付内容

完成磁盘传输链路和两个下载入口。复用两个上传入口追加版本，保留已有文件属性。

[实施规格](../spec.md) · [对应设计](../../../docs/file/upload/design.md) · 阶段 1 · F01 F02 F03 · [联调场景](../../../docs/file/upload/design.md) 14 16 17 19

## 验收条件

- [ ] Integration Test　同时基于 V3 追加只能有一次生成 V4。另一会话修正 baseVersion 后复用原内容。缺少基础版本被拒绝。
- [ ] Integration Test　恢复历史版本生成新版本。当前版本 ID 和编号一致，固定版本下载不会串档。检查磁盘范围读取和切换版本续传。
- [ ] Static Analysis　对照传输 OpenAPI 检查路由、参数、返回体、流式响应及 ABP 错误结构。

## Comments
