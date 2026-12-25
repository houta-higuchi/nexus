# Nexus AI 助手

独立 Vue 3、TypeScript、Vite 应用。当前仅可使用合成样本。个人会话绑定助手，通过同源 BFF 登录，浏览器不保存访问令牌。页面刷新只恢复会话与观察回答。

## 本地演示

使用 Node.js 24.19.0 和 pnpm 10.33.4。按[后端说明](../../nodejs/README.md)安装依赖。在 `nodejs/` 执行以下命令。

```sh
pnpm --filter @nexus/ai-api build
node services/ai-api/test/demo.mjs
```

第二个终端进入本目录后执行以下命令。

```sh
pnpm install --frozen-lockfile
pnpm dev
```

在浏览器打开 http://127.0.0.1:5669/ ，使用合成账号。可选择写作助手和深度模式，输入“准备一次项目会议”。本地 BFF 与 Nest 位于同一隔离进程，仅使用合成身份，登录凭据保存在有时限的 HttpOnly Cookie。单进程记录随服务退出清空。示例模型仅展示预先批准的示例与合成查询摘要。请勿输入真实资料。

## 自动化检查

后端构建后，在本目录运行。浏览器测试使用本机 Google Chrome，自行启动独立的随机端口服务。

```sh
pnpm typecheck
pnpm build
pnpm test
```

## 同源 SSO 接入

参照[新站点指南](../../docs/iam/login/third-client.md)，应用代码为 `Assistant`，客户端例如 `assistant-web`，权限 `Assistant.Access`。登记独立 HTTPS 站点与回调，由 WebGateway 以 `Site=Assistant`、`Assistant__Home`、`Assistant__ClientId`、`Assistant__Secret` 和 `Assistant__Api` 等参数托管本应用的 dist。网关转发到部署指定的 HTTPS API。见[网关配置](../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)。

通过受信配置为 API 提供 `ASSISTANT_ISSUER`（AuthServer HTTPS 根地址）、`ASSISTANT_CERT`、`ASSISTANT_KEY`（本地 API 的 PEM 证书和私钥路径）。在 `nodejs/` 执行 `node services/ai-api/dist/chat-main.js`，仅监听 127.0.0.1 的 3001 端口。网关、API 和 AuthServer 需使用互信证书。API 每次请求向固定的 `/auth/session?application=Assistant` 复核 Bearer，拒绝自动重定向、错误受众和缺失应用准入。此入口不含合成登录页，回答能力仍仅限合成模型。真实应用登记与联调未验证。

## 历史会话

提问“准备会议”后新建另一条会话。打开“历史会话”，按“负责人”搜索回答正文，点击标题回到命中分支。可以重命名、置顶或归档，刷新后在“已归档”中找回并取消归档。删除会永久清除合成会话与关联任务，正在执行时请先停止或等待结束。按下文“我的任务”启动持久演示，还可验证 API 重启后的历史。默认单进程模式只保留至后端进程退出。运行 `node --test test/library.test.mjs` 检查两个浏览器账号的隔离与操作。

## 编辑和比较提问

用合成账号在“合成资料范围”中选“仅 A、B”，发送“准备一次项目会议”。点击“编辑提问”，改成“制定本周工作计划”，范围改为“仅 A”后发送。页首的“会话分支”可切回原提问及回答，继续追问沿用所选分支的范围和模型。刷新保留分支选择。A、B 均为本地 v1 合成样本，不访问真实文件。

长会话会在发送给模型前按[上下文规则](../../docs/ai/context/design.md)裁剪。若问题本身超过当前模型窗口，请缩小范围后重新发送。

## 我的任务

按[持久读取说明](../../nodejs/README.md)在独立合成数据库上启动 API 和 Worker，再运行本应用。通用助手选择自动范围，发送“等待读取 A 和 B”。A 可立即读取，首次登记的 B 需要 15 秒模拟处理。等待时可关闭页面和重启 Worker。再次进入站点，点击“我的任务”查看完成通知，通过“返回会话”核对结果。相同共享范围内已就绪的版本无需重复等待。另可发送“等待读取 缺参数”，在提示后补充“只看 A”。

构建后端后，在本应用使用同一个 `ASSISTANT_TEST_DB` 环境变量运行 `node --test test/tasks.test.mjs`，测试自行启动独立的 BFF 与两个先后运行的 Worker，使用随机合成共享范围。没有该变量时测试会跳过。

## 本地附件入口

当前应用关闭附件上传，文件拖放和含文件的粘贴均不提交，纯文本可照常输入。请勿把私有资料放入共享目录。按[后端说明](../../nodejs/README.md)构建后，在本应用执行 `node --test test/attachments.test.mjs` 验证桌面和小屏。另设专用临时 PostgreSQL 16 的 `ASSISTANT_TEST_DB` 可运行[合成附件场景](../../docs/ai/assistant/changes/0034-30-private-attachments.md)。只有独立测试页和测试父进程可传入固定样本。真实 File 和 IAM 接入仍为 BLOCKED。

## 从合成来源发起提问

在 `nodejs/` 使用 `node services/ai-api/test/demo.mjs 3001 files` 启动回环演示，助手应用仍在本目录执行 `pnpm dev`。打开 http://127.0.0.1:5669/bff/file-demo ，勾选设备手册 v3、维修记录 v1，点击“询问 AI”。登录选择“林舟”，核对输入框上方的“仅选中资料”再提问。另用全新浏览器会话选择“陈晨”可复现重选提示。

来源页面仅模拟 File Admin，固定使用林舟的合成身份。启动链接两分钟有效。会话只显示和提交这次选定的文件版本，不提供正文或真实文件问答。生产宿主关闭启动功能，真实 File Admin、SSO 和 File 逐版本授权联调仍为 BLOCKED。见[启动设计](../../docs/ai/assistant/design.md)。

## 执行中的操作

要预留操作时间，可在 `nodejs/` 改用 `node services/ai-api/test/demo.mjs 3001 controlled` 启动演示。这个模式只返回会议或计划示例，以“等待”开头的问题会在回答前等待 15 秒，例如“等待会议”。

回答期间可在输入框填写条件并按“立即补充”，助手会在本轮结束时接收条件，界面以新回答替换旧片段。用“完成后发送”连续排队，每次追问都会单独执行。“停止任务”只取消当前任务。看到“停止请求已受理”后，请以回答下的“任务已停止”为准。

浏览器断开时保留服务端任务。连接恢复后以当前有权查看的会话覆盖旧内容，从快照水位继续接收事件，不重发问题。服务进程重启会丢失本地会话。运行 `node --test test/controls.test.mjs` 可用受控模型重现执行中操作与断线续接。

## 对照合成设备手册

使用默认演示启动命令，在通用助手的自动范围询问“E001 近期上报是否异常？”，再追问“请对照手册”。也可以直接问“请结合手册核对 E001 近期数据”。演示按 2026 年 1 月 1～5 日 UTC 零时的合成样本显示，4～5 日记录缺失。设备服务给出测量和超限判定，手册 V3 给出阈值及建议。仅选中 A 或 B 时不开放这些工具。详见[查询设计](../../docs/ai/assistant/design.md)。

## 核验合成文本

使用默认演示命令启动，在“合成资料范围”选择“仅合成设备手册 V3”，提问“E001 上限是多少？”。事实和推断旁的 [1] 均可打开同一原文，核对 v3 第 3 行的 75℃。刷新后仍可点击，追问“事故原因是什么？”会提示缺少现场记录。

本演示只读取内置小型合成文本，支持按单个报警编号查询温度上限。不能预览或下载真实文件。见[核验规则](../../docs/ai/assistant/evidence.md)。

## 选择合成知识库

在回环演示的通用助手中选择“指定知识库”，勾选一个或多个库后提问。“全局（获准知识库）”选中当次可用的全部库。刷新后恢复该分支实际选择。林舟可见设备手册、会议记录和检修档案，陈晨看不到检修档案。从 File 启动的会话固定为原选择。详见[范围设计](../../docs/ai/knowledge/design.md)。

## 从合成来源等待文件并打开引用

按[后端文件等待说明](../../nodejs/README.md)设置独立数据库并启动 `file-wait` 模式。用本应用的 `pnpm dev` 打开 http://127.0.0.1:5669/bff/file-demo ，选择设备手册 v3，点击“询问 AI”，以林舟登录。看到“设备手册 · v3”后提问“E001 上限是多少？”。看到“正在解析资料”后运行一次后端 Worker。回答旁的 [1] 可核验 v3 第 3 行“E001 上限为 75℃。”。

在同一入口分别选择温控 Word v4、温控 PPTX v6 和温控 Markdown v8，询问“E001 上限？”。每次提问后运行 Worker，点击 [1]，核对 Word 第 4 段、幻灯片第 2 页的阈值框和 Markdown 第 505 行。Word 追问“E002 上限？”可打开表 1 第 2 行第 2 列。运行 `node --test --test-name-pattern 结构化文档 test/tasks.test.mjs` 自动复现。

同一演示可选择压力表 v2 和测量明细 v7，提问“E001 读数？”。运行 Worker 后，分别打开 [1] 和 [2]，核对压力工作表 A5:D5 的过期公式提示和 CSV 第 4 行。追问“E003 读数？”并再次运行 Worker，核对缺失缓存的提示。见[表格样本](../../docs/ai/knowledge/tables.md)。

在本应用使用相同 `ASSISTANT_TEST_DB` 运行 `node --test test/tasks.test.mjs`，覆盖浏览器刷新与独立 Worker 重启。仅使用合成来源、合成登录与临时数据库，真实 File 和 IAM 联调仍为 BLOCKED。

## 反馈一条回答

在已完成的回答下点击“反馈问题”，选择错误类别，按需填写修正建议后提交。页面给出反馈编号，供获准的维护者核查。仅使用合成内容，修正建议对获准人员可见。演示服务重启后记录清空，独立管理接口装配见[运行说明](../../nodejs/README.md)。

## 从引用打开 PDF 与图片

按[页区解析说明](../../fast-api/page-reader/README.md)设置 `NEXUS_PAGE_READER` 与 `TESSDATA_PREFIX`。API、Worker 和测试须继承相同环境。使用上文的合成 `file-wait` 模式，分别选择图文手册、扫描条 PNG 或扫描条 JPG 的 v3，询问“E001 上限是多少？”。在 Worker 处理后，打开 [1] 核对 PDF 第 32 页的 75℃ 或原图的识别区域。图片回答提示复核，点击后才可查看识别片段。在本目录运行 `node --test --test-name-pattern 从同版引用 test/tasks.test.mjs` 覆盖三种格式。

## 比较两版手册，核对合成设备上报

在 `nodejs/` 构建后执行 `node services/ai-api/test/demo.mjs 3001 comparison`，本应用运行 `pnpm dev`。仅使用林舟账号和通用助手。

1. 选择“全局（获准知识库）”，问“比较两版手册的 E001 上限”。回答列出旧机组 v2 和新机组 v3 的适用范围、上限与冲突。点击推断后的两个编号，分别核验第 2 行与第 3 行。
2. 取消勾选“旧机组手册”，问“核对 E001 故障上报与手册”。点击引用核对 v3 和带时间的原始合成读数。2026 年 1 月 4、5 日的零点记录缺失，读数只支持受限推断。

这是[隔离演示](../../docs/ai/assistant/evidence.md)，权限、设备和资料均为合成样本。本应用执行 `node --test test/comparison.test.mjs` 可用 Chrome 自动复现。

## 使用故障技能

按[管理应用说明](../ai-admin/README.md)在同一 managed 进程发布技能。刷新助手应用，以林舟登录，选择“维修助手”和自动范围，在“本轮技能”选择 fault-check，提问“核对 E001 故障”。点击 [1] 查看合成上报时段、对应读数和缺测提示。手动指定只在本轮生效。提问中加入“检查清单”可加载内置方法的同名参考资料。管理员配置了自动匹配时，提问还会按需组合其他获准方法。方法互斥时按提示选择一项重新提问。陈晨没有维修权限。运行 `node --test test/skills.test.mjs` 可用 Chrome 重现发布与核验。

## 用同一批证据重新生成或重新分析

按“核验合成文本”取得 E001 的 75℃ 回答。点击“重新生成”，新分支只列出原依据中的事实，点击引用仍可核对 v3 第 3 行。“会话分支”可切回包含推断的原回答。若上一轮没有可用引用，例如“事故原因是什么？”，重新生成会提示重新分析。

“重新分析”先显示原问题的资料范围。确认后重新核对版本并按需执行只读查询。侧栏当前选择不会覆盖原范围，要改范围请使用“编辑提问”。退出授权范围的旧版本会阻止整个会话重新载入，此时请从当前获准资料新建会话。运行 `node --test test/chat.test.mjs` 验证操作。

## 首个里程碑隔离回归

按[后端说明](../../nodejs/README.md)构建 AI API，配置专用临时 PostgreSQL 16 的 `ASSISTANT_TEST_DB` 和[页区进程](../../fast-api/page-reader/README.md)的 `NEXUS_PAGE_READER`、`TESSDATA_PREFIX`。在本应用执行以下命令。

```sh
node --test --test-concurrency=1 --test-name-pattern 'T16|从同版引用' test/tasks.test.mjs
```

Chrome 从合成来源选择图文手册 v3。测试截断 SSE，重启 Worker，发布 v4，重复唤醒处理，再从同一会话核验第 32 页。追问事故原因时显示缺证提示。点击资料旁的“新会话询问最新版”，确认知识库范围并提问。新会话提交 `latestFileId`，等 v4 就绪后按新版本核验。原会话仍固定 v3。测试通过父进程控制版本、通知和撤权，未提供 HTTP 控制入口。缺少数据库或解析器时测试会跳过。真实 File Admin、IAM 和下载依赖仍见[验收记录](../../docs/ai/assistant/changes/0036-32-file-qa-milestone.md)。

## 管理个人记忆

在普通会话选择“个人记忆”，没有会话时会先创建一条空会话并固定当前助手。选择回答格式、回答语言或详略程度，在对应行保存。再次选择并保存可以更正，点击“手动保存”可回看来源会话。单项删除只影响当前助手，关闭和清空影响本人的全部助手。临时会话没有管理入口。

自动提取默认关闭。可在个人记忆面板开启，选择自动范围，发送“我习惯用分点回答”。回答完成后重新打开面板，核对待确认偏好和来源，确认后生效，也可直接删除。提取后 30 天到期。停用可保留记录并阻止召回。关闭自动提取仍可使用已经确认的偏好。

默认回环演示只在进程内保存。跨重启的偏好演示见[后端说明](../../nodejs/README.md)。合成回答使用固定示例，偏好以实际模型请求为准。执行 `node --test test/library.test.mjs` 覆盖浏览器操作。见[个人偏好说明](../../docs/ai/memory/design.md)。
