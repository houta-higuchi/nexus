Status: ready-for-agent
Blocked by: None

# 48: H5 技术原型验证

**What to build**

用合成消息和可控事件流验证移动端设计在四类目标环境的可行性，可与后端原型并行。

Phase 0 · 规格用户故事 81、82、85、87 · 验收 T26

**外部前置条件**　各目标环境需要可自动驱动的设备和宿主。缺少环境时分别记 BLOCKED，仍可先验证其他环境。必需验收无法由四类自动化测试覆盖时返回 needs_input。

**不涉及范围**　真实企业数据、生产登录验收、宿主免登或正式业务工程。

## 验收条件

- [x] Build Verification · 构建 Vue 3、TypeScript、Vite、Pinia、Vue Router、Vant 4 原型，记录版本、复现命令和产物。桌面与移动视图可由同一入口加载。
- [ ] Integration Test · 分别在 iOS Safari、Android Chrome、企业微信和钉钉内置浏览器模拟登录回跳，目标消息保持一致。记录系统与宿主版本、自动化命令、观察结果及限制。
- [ ] Integration Test · 打开和关闭软键盘、横竖屏切换、平板分屏时核对可视区域与控件位置。输入框和发送按钮可见可点，页面无整体横向溢出。切换布局后仍定位到同一合成分支的原消息。
- [x] Integration Test · 可控 SSE 逐段发送合成回答，模拟弱网、切后台和断流。返回前台按快照和水位续订，回答无重复，不重发提问。记录失败条件与候选处理方式。

## 实施约束

实施前登记变更。限前端原型和自动化测试。原型仅验证环境和交互，模拟回跳不作为真实 SSO 通过证据。

## Comments

基线 `3dbedda6`，按[实施登记](../../../docs/ai/assistant/changes/0100-h5-implementation.md)复用现有助手及受控合成演示。见[复现命令、依赖版本、产物与环境表](../../../apps/ai-assistant/README.md#h5-技术原型)。仅变更前端原型、浏览器测试、依赖与说明，身份、业务 API 和授权映射不变。

Static Analysis、Build Verification 通过。在 `nodejs/` 完成冻结安装与构建，在 `apps/ai-assistant/` 执行 `corepack pnpm typecheck`、`corepack pnpm build`。Integration Test 通过桌面 Chrome 合成模拟。新增 `test/h5-probe.test.mjs`，复现并修正输入框被模拟键盘遮挡、已追问后回跳覆盖旧消息地址和切后台不停订的问题。重新核对身份及会话后按快照水位续订，重复片段和断流未造成重复提问、重复回答或取消命令。

T26 真实宿主验证仍为 BLOCKED。iOS Safari 缺可驱动设备，Android Chrome 无已连接设备及可用 AVD 镜像，企业微信和钉钉分别缺可驱动的移动宿主与隔离账号。系统和宿主版本均未取得。模拟回跳及可视区域变更不能证明真实 SSO、系统软键盘、旋转和分屏通过。
