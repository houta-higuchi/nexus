Status: ready-for-agent
Blocked by: 14

# 17 kkFileView 预览与图片缩略图

## 交付内容

通过受控入口接入可选 kkFileView。按版本区分缓存，异步生成图片缩略图，其他格式使用类型图标。

[实施规格](../spec.md) · [对应设计](../../../docs/file/explorer/design.md) · 阶段 4 · F06

## 验收条件

- [ ] Integration Test　在隔离部署使用代表性样本验证双击大窗、全屏、右侧预览及历史版本。相同文件名和不同版本不串档，记录实际通过的格式。
- [ ] Integration Test　禁用、超时和不支持格式均显示原因，不影响浏览、上传和下载。缩略图失败后可重新生成，同一内容可复用缩略图。
- [ ] Static Analysis　不向浏览器下发存储密钥或物理路径。预览文件来源受到限定。

## Comments
