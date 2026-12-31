Status: ready-for-agent
Blocked by: 20, 24, 49

# 54: H5 文件与知识库选择

**What to build**

用户从手机直接发问，或通过加号选择 File 已有文件及版本、指定知识库，在发送前确认范围，收到与所选范围一致的回答。

Phase 2 · 规格用户故事 2、3、4、5、39、40、86、97、98、99 · 验收 T28

**外部前置条件**　真实 IAM 委派、File 逐文件及版本授权、获准知识库和隔离测试资料。缺失时对应联调记 BLOCKED。

**不涉及范围**　本地上传、拍照、相册、语音、扫码及 File Admin 改造。原文阅读与重新生成由 50 验收。

## 验收条件

- [ ] Integration Test · 四类目标环境直接提问时默认自动模式。切换到仅选中资料后，发送前显示文件名、版本和范围。用不同版本中相互冲突的内容核对回答，已有版本不重复上传。
- [ ] Integration Test · 指定一个或多个获准知识库，使用可区分的资料核对实际回答和引用范围。无权库名称不显示，不越过限定范围。
- [ ] Integration Test · 空限定、缺版本、选择过期或撤权后提示重选，不静默改用最新版或扩大范围。授权不可确认时停止交付受保护内容。
- [ ] Integration Test · 加号中没有本地上传或设备采集入口。可粘贴文字，粘贴图片、混合剪贴板内容或拖入文件均不创建附件、不触发上传。

## 实施约束

实施前登记变更。仅在同一助手工程实现前端与自动化测试，复用公开契约。按 H5 验收环境分别记录结果，执行应用类型检查、构建和相关回归。

## Comments

2026-12-27 · 基于 26ccdeab 按[实施登记](../../../docs/ai/assistant/changes/0100-h5-implementation.md)接入移动加号。仅合成 BFF 明示 `demo=true` 后提供原有固定样本和当前助手获准的库。沿用 Assistant 本人身份、助手列表、会话创建与读取、消息提交及原版引用契约，不增加路由、清单、授权或发布配置。个人站点仍只允许自动范围，携带演示启动参数也不提交创建请求。

在 `apps/ai-assistant` 运行 `corepack pnpm typecheck`、`corepack pnpm build` 通过。macOS 26.6.2、桌面 Chrome 159 小屏合成验证共 11 项通过。

- `node --test --test-concurrency=1 test/h5-sources.test.mjs test/launch.test.mjs` 验证新会话默认自动、选合成手册 v3 后核验 75℃、刷新保留范围、空库与撤库、提交时 403 和 503、启动会话恢复缺少原版本或撤权、个人站点关闭选材。范围失效提示重选，不能自动改到新版或全局。
- `node --test --test-concurrency=1 test/chat.test.mjs test/comparison.test.mjs test/controls.test.mjs` 核对无权库隐藏、双库中 v2 第 2 行 70℃ 与 v3 第 3 行 75℃、缩至单库后引用排除旧版，以及排队和续订。
- `node --test --test-name-pattern 未接通受控附件 test/attachments.test.mjs` 核对加号无设备入口，合成文本粘贴事件未被阻止，图片、混合剪贴板与文件拖入被拦截，未创建附件或发送上传请求。

T28 **BLOCKED**。工单 20 真实前置未满足。助手契约尚无获准 File 文件及版本列表，无法从手机枚举同一真实文件的多个版本。冲突样本通过合成知识库验证。真实 IAM 委派、逐版本授权、获准知识库与隔离资料待联调。iOS Safari 缺可驱动设备，Android Chrome 缺有效镜像或设备，企业微信、钉钉各缺移动宿主与隔离账号，均无实测系统和宿主版本。以上合成结果不勾选真实宿主验收项。
