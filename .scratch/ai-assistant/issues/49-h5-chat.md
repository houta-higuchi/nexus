Status: ready-for-agent
Blocked by: 10, 48

# 49: H5 登录与基础对话

**What to build**

用户通过统一入口登录，在手机直接输入文字并逐段阅读回答。切换助手时新建会话，旋转设备时保留当前消息。

Phase 1 · 规格用户故事 81、82、83、84、87、88、89、90、92、93、96 · 验收 T27

**外部前置条件**　IAM 助手应用准入、SSO 回跳及四类目标浏览环境。使用隔离合成资料。缺失时对应联调记 BLOCKED。

**不涉及范围**　宿主免登、附件上传、独立移动应用。历史和个人链接由 51 验收，任务操作由 52 验收，回答反馈由 53 验收。

## 验收条件

- [x] Build Verification · 在助手应用根目录执行类型检查并构建。桌面、手机和平板使用同一产物和入口。
- [x] Static Analysis · 检查共享路由、状态、通信和订阅逻辑的依赖方向，共享层不依赖具体视图。
- [ ] Integration Test · 在 iOS Safari、Android Chrome、企业微信及钉钉内置浏览器分别验证登录态有效时直达、未登录时经 IAM 回跳、无应用准入时拒绝。退出换号后旧内容和迟到回答不可见。
- [x] Integration Test · 普通入口默认使用上次仍获准的助手。失效提示重选，无助手时禁止发送。顶栏切换助手创建新会话，新问题绑定新助手。
- [ ] Integration Test · 键盘弹起后输入框和发送按钮可见可点。中文选词与换行不误发，发送一次只出现一条提问。旋转或分屏后仍定位原分支的当前消息。
- [x] Integration Test · 逐段显示 Markdown，长代码和宽表格在块内横向滚动，危险标记不执行。切换浅色、深色和跟随系统时仍可阅读同一回答。

## 实施约束

实施前登记变更。仅在同一助手工程实现前端与自动化测试，复用公开契约。按 H5 验收环境分别记录结果，执行应用类型检查、构建和相关回归。

## Comments

基于 48 合入点 `158d8d07`，已登记[实施范围](../../../docs/ai/assistant/changes/0100-h5-implementation.md)。复现见[助手说明](../../../apps/ai-assistant/README.md#手机对话)。沿用同源 BFF 与 Assistant 本人授权，首发站点不展示未登记的演示操作，不更改 API、清单、角色或发布配置。

- Build Verification 与 Static Analysis 通过。在助手根目录运行 `corepack pnpm typecheck`、`corepack pnpm build`。检查共享 API、订阅、分支路由和状态依赖，无移动视图引用。
- Integration Test 在桌面 Chrome 合成环境分项通过。覆盖新旧会话绑定、按身份恢复助手、失效和无可选助手、主题、断流片段和危险标记、中文组合输入与回车、连点幂等、双标签退出及完成后撤权。原小屏入口改走菜单，保留原有 chat、comparison、controls 与 library 断言。
- T27 移动登录与真实键盘、旋转、分屏仍为 BLOCKED。iOS Safari 缺设备，Android Chrome 缺连接设备或可用镜像，企业微信与钉钉分别缺移动宿主和隔离账号，均未取得版本。桌面模拟不作为移动真实 IAM 或设备验收结果。
