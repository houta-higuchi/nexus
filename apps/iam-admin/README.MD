# IAM平台前端应用

## 技术栈
- Vue 3 + TypeScript
- 基于开源框架 Vben Admin v5.7.0（Ant Design Vue）
- Vite + pnpm（Node 24）

## 功能模块
- 当前已实现：通过本站 BFF 获取用户，登录后恢复工作位置。顶部“切换应用”列出已授权且启用的应用，“全部应用”返回统一门户，点击头像进入统一个人中心。未接管时拥有 IAM.Users 权限可在 `#/users` 查询、新增、编辑、启停、解锁、重置密码和删除用户。需配置 [IAM API 宿主](../../aspnet-core/README.md) 和网关 IAM__Api。

- [IAM 管理操作迁移](../../docs/iam/authorization/iam-migration.md)接管后，菜单按会话返回的列表资格生成，用户、角色、业务应用和客户端的操作按具体资格显示。角色授权和用户分配角色还需要读取各自选项的资格。权限变化后刷新页面，下一次独立请求会立即按当前授权复核。

- 角色管理员勾选 `IAM.Organizations` 并向组织管理员显式分配该角色。在 `#/organizations` 新增组织、选择上级或停用空闲组织。具备 `IAM.Users` 时，在用户管理的「组织任职」中选择主组织与兼职，移除岗位并清空主组织和兼职即结束所有任职。有 `IAM.Audit` 的人员可在安全审计查看变更前后记录。

- 同时具备 `IAM.Users`、`IAM.Roles` 和 `IAM.Organizations` 的管理员在用户管理「组织角色」里填写授权组织、角色与原因。默认分配永久有效。开启「临时代理」后填写本地起止时间，开始时生效，到结束点失效。分配历史按授予时间倒序展示授权人、原因、区间和撤销人。点击「撤销分配」并确认仅撤销该条来源。页面时间使用浏览器本地时区，最终有效范围由 IAM 在每次读取时判定。参见[接口说明](../../aspnet-core/README.md#按组织分配角色)。

- 平台管理员在用户管理中选择分厂管理人员的「管理委派」。先选择人员、组织、可维护角色、可代授角色、应用和已有共享策略，再授予办理操作必需的 IAM 管理功能。人员和组织都是明确的白名单。需要限定期限时同时填写本地起止时间。留空两个时间表示长期委派。提交六组空名单可收回委派范围，仍需按需收回管理功能。分厂在「组织角色」中只能选择获准代授的业务角色。有限期的委派须开启临时代理，分配时间限定在委派窗口内。代授不赋予操作者读取业务数据的资格。参见[委派接口](../../aspnet-core/README.md#管理委派)。

- 在 `#/roles` 的「授权」中配置应用访问权和内置权限。选择业务功能所属应用，再点角色行的「业务功能」勾选已发布功能。关联入口只读，普通关联、强制功能和必需权限分别展示。若版本冲突，先核对尚未保存的选择，再重新读取当前版本。参见[角色功能与共享详情](../../docs/iam/authorization/api-permission.md#角色功能与共享详情)。

- 持有 `IAM.MandatoryPolicies` 且未设管理委派的独立管理员在 `#/mandatory-policies` 读取应用、模块和资源对应的[强制策略](../../docs/iam/authorization/policy-engine.md#资源强制策略)。选择模块已登记的执行器，填写公司 UUID 和最高密级。保存后从下一次独立授权起生效。版本冲突时保留输入，核对后可放弃修改并重新读取。

## 目录结构

```text
apps/iam-admin/
├── src/                  # 应用源码（沿用 Vben apps/web-antd 结构）
├── vendor/vben/          # Vben v5.7.0 私有拷贝（不与其他应用共享）
├── vite.config.ts        # Vite 配置
├── pnpm-workspace.yaml   # 独立 workspace（catalog 来自 Vben v5.7.0）
└── .env*                 # 应用标题、命名空间、路由模式
```

Vben vendor 的来源、复制清单与升级方式见 `vendor/vben/VENDOR.md`。

## 环境要求

- Node.js 24（建议 24.19.0，见 `.nvmrc`）
- pnpm 10.33.4（`corepack enable && corepack prepare pnpm@10.33.4 --activate`）

## 开发

```bash
nvm use            # 或手动切换到 Node 24
cd apps/iam-admin
corepack pnpm install
corepack pnpm dev  # http://localhost:5666
```

真实登录需构建后接入 [WebGateway](../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)。

注意：

- 本应用是独立 pnpm workspace 根，所有命令必须在 `apps/iam-admin` 下执行；不要在 Nexus 仓库根创建 pnpm workspace/lockfile。
- 安装时 `postinstall` 会为 `vendor/vben` 生成 stub 产物；若清理过 `dist`，执行 `corepack pnpm -r run stub --if-present`。

「我的权限」默认列出本人全部有效权限的组织上限。点击任职组织只查看该组织的结果，点击「全部组织」恢复合并视图。选择只影响本页。

同时具备 IAM.Users、IAM.Roles 和 IAM.Organizations 时，在「用户管理 → 组织角色」选择任职组织、角色并填写分配原因。「撤销分配」仅撤销选中来源。结束任职会撤销对应的组织角色，重新加入需要重新分配。系统管理员仅使用全局分配。参见[组织角色接口](../../aspnet-core/README.md#按组织分配角色)。

具备以上三项权限时，在「组织管理 → 岗位管理」为组织新增岗位、调整关联角色或停用岗位。岗位所属组织固定，保存后影响所有在岗成员。在「用户管理 → 组织任职」同时调整主组织、兼职组织和任职岗位。保留仍需任职的兼职和岗位。跨部门调动时移除原部门和对应岗位，选择新部门和新岗位。本人可在「我的权限」刷新查看范围，管理员可在安全审计中查看调整前后记录。参见[岗位授权与调动](../../aspnet-core/README.md#岗位授权与调动)。

具备 IAM.Roles 时可在「角色管理」分别设置应用访问权和功能权限。同时具备 IAM.Users 时可在「用户管理」分配多个全局角色或清空。保存后下一次请求使用新授权，刷新页面重新加载菜单。详见[角色接口](../../aspnet-core/README.md)。

具备 IAM.Applications 时可在「业务应用」维护应用信息，具备 IAM.Clients 时可在「OAuth 客户端」为已注册的应用登记多个客户端。创建或轮换时请立即将密钥存入安全配置，关闭弹窗后无法再次查看。详见[应用与客户端接口](../../aspnet-core/README.md)。

具备 IAM.Sessions 权限时可在「在线会话」查看各用户当前登录的设备。具备 IAM.Users 权限时可在「用户管理」选择「强制下线」，确认后该用户所有浏览器会话失效，账号仍可重新登录。

## 权限清单

具备 IAM.Applications 的管理员可在 [权限清单](src/views/manifests/index.vue)（`#/manifests`）输入应用与模块编码。填写历史版本比较改动，或粘贴候选清单预检路由、覆盖及授权冲突。页面只读取和预检，激活仍由限定发布身份完成。接口、版本与限制见[清单升级说明](../../docs/iam/authorization/registration.md#升级预检与覆盖)。

## API 管理

同时具备 IAM.Applications 和 IAM.Roles 时，在 [API 管理](src/views/apis/index.vue)（`#/apis`）填写应用和模块，可按分组筛选，或检索名称、编码、路径和主体。查看发布版本、路由参数、强制条件及按功能生效的角色。分组需与清单声明一致。角色仅表示该角色自身满足功能条件，用户实际访问还受应用准入和内置权限约束。

勾选同一模块的入口并点击「批量修改」，可统一停用、解除停用、调整主体或替换普通关联。留空主体保留原限制。提交发生版本冲突时核对差异，再点击「重新读取并放弃修改」选择新版本上的入口。参见[API 管理说明](../../docs/iam/authorization/api-permission.md#api-管理)。

## 安全审计

具备 IAM.Audit 权限后，在 `#/audit` 查看按时间倒序排列的登录和操作记录。输入响应头 X-Correlation-Id 的值查询同一请求产生的记录，清空并查询可恢复全部可见记录。

输入任一跳的决策标识后点击「按决策标识查委派链」，或输入该跳的 IAM 关联请求 ID 后点击「按关联请求查委派链」。按发生时间查看原始主体、直接调用方、两端应用与操作、授权版本和拒绝原因。受管理委派限制的审计员只能看到获准人员与应用范围内的裁剪结果。详见[检索委派链](../../docs/iam/authorization/delegated-calls.md#检索委派链)。管理操作接管后还需要 IAM.Audit.List。

## 浏览器集成测试

在本应用根目录安装依赖后执行 `pnpm test`。测试使用 Node 自带测试框架和开发依赖 `playwright-core`，默认启动本机 Google Chrome。可用 `CHROME_PATH` 指定兼容的 Chrome 或 Chromium 可执行文件。

测试在本机临时端口启动 Vite，每个用例使用独立浏览器上下文，结束后自动关闭。单独验证表单可执行 `pnpm exec node --test tests/form.test.mjs`。独立宿主使用本应用的 Vben 适配器，无需启动网关或后端。

角色页的「业务功能」支持按清单贡献项配置本人、授权组织、子树及全部范围。留空时该功能不授予相应用途的行权限。参见[角色范围设置](../../docs/iam/authorization/data-permission.md#角色范围设置)。

在「共享条件组」选择新建，填写名称后按「全部满足」或「任一满足」添加条件和子组，在至少一个已勾选功能的用途范围选「本次新建的策略」并保存。其他角色可直接选「共享 · 名称」。修改已有策略会影响同应用所有引用角色。组合包含本人、授权组织、主组织、上级工厂或上海业务日期，规则见[共享行策略](../../docs/iam/authorization/data-permission.md#共享行策略)。

已登记的业务资源还可选「本人参与项目」「指定项目」「指定工厂」。选择来源用途，输入关键词后点「查找」，用「加载更多」翻页。选择器只返回可委派的选项，保存时会重新校验。已有引用显示标识，可从当前的有效选项重新选择。详见[业务选项与项目成员](../../docs/iam/authorization/data-permission.md#业务选项与项目成员)。

角色页在用途范围下按[字段读取选项](../../docs/iam/authorization/field-permission.md#角色字段读取配置)保存明文、脱敏或隐藏。运行 `corepack pnpm exec node --test --test-isolation=none --test-concurrency=1 "$PWD"/tests/product-fields.test.mjs "$PWD"/tests/role-features.test.mjs` 可验证角色保存及不同记录的展示。商品页使用[独立浏览器测试入口](tests/products.html)，不加入生产路由。

在「业务功能」的[原值查询](../../docs/iam/authorization/field-permission.md#查询与派生字段)分别选择筛选、排序和分组统计。隔离商品测试页根据服务端返回的成本能力显示查询控件。撤权后再次查询若返回 403，可点「重读列表」重新取得可用条件。

在「业务功能」中为导出单独选择范围、字段读取级别与「允许导出」。测试页的「导出商品」每次打开都重新读取可选列，确认时重新请求文件。见[独立导出](../../docs/iam/authorization/field-permission.md#独立导出)。

## 用户资料字段试点

受限发布者在隔离环境登记[用户资料清单](../../docs/iam/authorization/field-permission.md#用户资料试点)后，用户管理只在本页有人可见联系方式时展示相应列。详情与编辑每次打开都会按当前授权重新读取。脱敏号码仅作展示。编辑只提交发生变化且获准写入的字段。权限变更导致提交失败时，可取消并重新打开获取新权限。试点前的原有管理流程仍可用。

用户资料试点的「角色管理 → 业务功能」按用途选择范围和读取级别，在「允许写入」勾选可编辑的敏感字段。用户名明文和用户名筛选分别配置。启用、锁定、时间和角色集合按用途授权。状态和角色缺失时关闭相应操作。仅需修改姓名的客服无需勾选联系方式。未配置相应用途范围时，保存会同时移除字段许可。参见[用户资料试点](../../docs/iam/authorization/field-permission.md#用户资料试点)。

## 机器身份

需要 IAM.Clients 与 IAM.Roles。先在角色管理按应用设置访问权、功能和同时适用的机器种类。允许机器的角色不能使用本人范围或依赖用户分配的共享条件组。在机器身份页按种类新增，客户端编号全局唯一。密钥只在创建成功时展示，关闭前请保存到受保护配置。调整授权支持清空角色与停用身份。详见[机器身份独立调用](../../docs/iam/authorization/machine-identities.md)。

## 有效权限解释

需要 `IAM.Users`、`IAM.Roles` 和 `IAM.Audit`。细分操作接管后还需用户列表、角色列表与审计查询权限。可在 `#/explanations` 检索用户，填写组织和具体记录，选择资料列表、详情或编辑，核对命中来源、字段与版本。参见[查询与适配范围](../../docs/iam/authorization/effective-permissions.md)。独立页面测试执行 `corepack pnpm exec node --test tests/explanations.test.mjs`。

### 角色变更影响模拟

具备有效权限解释资格时，在「角色管理 → 业务功能」点击「模拟影响」，核对角色、组织和成员。填写样本可查看记录增减与字段差异。输入变化后重新模拟，确认后按预览基线提交。参见[模拟与并发提交](../../docs/iam/authorization/effective-permissions.md#保存前模拟角色和共享策略)。专项测试执行 `corepack pnpm exec node --test "$PWD"/tests/role-simulation.test.mjs`。
