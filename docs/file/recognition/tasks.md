# 文件智能识别与治理五阶段路线图

[设计入口](README.md) · [需求决策](requirements.md) · [评测口径](evaluation.md) · [AI 验收基线](../../ai/assistant/tasks.md)

**五阶段尚未完整交付。** [父工单 #300](https://github.com/houta-higuchi/nexus/issues/300) 汇总 48 项工作。[本地隔离集成](changes/0010-integration.md)覆盖第一阶段 5 项和第五阶段 1 项的部分能力，均未完成整单验收。[Nexus Project](https://github.com/users/houta-higuchi/projects/2) 维护进度，直接前置、外部条件和验收记录以 GitHub Issues 为准。沿用已确认的设计，未另建开发规格。

| 阶段 | 用户可见成果 | 依赖与验证重点 |
| --- | --- | --- |
| 一　确定性识别 | 无需模型，从文件名、可信来源、手动目录和属性补全。支持来源、保护、版本、冲突、人工确认和自动归档 | 复用 File 上传与 Worker。用合成报告验证无标签上传、确定性校验、回填、换版失效、纠错与补偿。真实读写需新增授权通过评审与验证 |
| 二　文档理解 | 文件名无业务信息时从正文、表格、图片或条码提取，查看原版证据 | 依赖一及 Knowledge、Model、按用途读取与提取契约。先验证文字层 PDF、TXT、Markdown，再按格式验证 Office、OCR 和解码。缺少相应能力的路径关闭 |
| 三　自主探索 | 未知文件归集、样本或自然语言生成方案、审核同步和纠错建议 | 依赖二及受控 Agent、样本权限、审核清单。验证草稿不能落标、逐文件重验、拒绝抑制和试运行 |
| 四　业务补全 | 从获准标识查业务对象、补全字段并持续同步 | 依赖一及公开业务查询、范围与委派。具备条件可与二、三并行。验证歧义、一对多、不越权、有限重试和外部只读 |
| 五　资产治理 | 历史分析、字段归一、治理建议、归档预演和周期报告 | 综合三、四的结果。全量结论依赖稳定清单，行为分析须独立授权。验证抽样与实测分离、无副作用预演和授权变化 |

## GitHub 工单索引

左列是功能内部编号范围。右列按相同顺序列出真实 GitHub 编号。每张子工单的验收项使用 FR 加内部编号和项次，例如 FR08.1。阶段表示交付范围，跨阶段工作可按直接前置并行。

| 功能内编号 | 验收主题 | GitHub Issues |
| --- | --- | --- |
| 01～04 | 授权、兼容与定义 | [#309](https://github.com/houta-higuchi/nexus/issues/309) · [#310](https://github.com/houta-higuchi/nexus/issues/310) · [#311](https://github.com/houta-higuchi/nexus/issues/311) · [#312](https://github.com/houta-higuchi/nexus/issues/312) |
| 05～08 | 方案与自动生效 | [#313](https://github.com/houta-higuchi/nexus/issues/313) · [#314](https://github.com/houta-higuchi/nexus/issues/314) · [#315](https://github.com/houta-higuchi/nexus/issues/315) · [#316](https://github.com/houta-higuchi/nexus/issues/316) |
| 09～12 | 上传、匹配与审核 | [#317](https://github.com/houta-higuchi/nexus/issues/317) · [#318](https://github.com/houta-higuchi/nexus/issues/318) · [#319](https://github.com/houta-higuchi/nexus/issues/319) · [#320](https://github.com/houta-higuchi/nexus/issues/320) |
| 13～17 | 保护、换版与恢复 | [#321](https://github.com/houta-higuchi/nexus/issues/321) · [#322](https://github.com/houta-higuchi/nexus/issues/322) · [#323](https://github.com/houta-higuchi/nexus/issues/323) · [#324](https://github.com/houta-higuchi/nexus/issues/324) · [#325](https://github.com/houta-higuchi/nexus/issues/325) |
| 18～20 | 文本、异步协作与 PDF | [#326](https://github.com/houta-higuchi/nexus/issues/326) · [#327](https://github.com/houta-higuchi/nexus/issues/327) · [#328](https://github.com/houta-higuchi/nexus/issues/328) |
| 21～24 | 表格、文档与图像 | [#329](https://github.com/houta-higuchi/nexus/issues/329) · [#330](https://github.com/houta-higuchi/nexus/issues/330) · [#331](https://github.com/houta-higuchi/nexus/issues/331) · [#332](https://github.com/houta-higuchi/nexus/issues/332) |
| 25～27 | 语义、成本与评测 | [#333](https://github.com/houta-higuchi/nexus/issues/333) · [#334](https://github.com/houta-higuchi/nexus/issues/334) · [#335](https://github.com/houta-higuchi/nexus/issues/335) |
| 28～31 | 方案生成与探索 | [#336](https://github.com/houta-higuchi/nexus/issues/336) · [#337](https://github.com/houta-higuchi/nexus/issues/337) · [#338](https://github.com/houta-higuchi/nexus/issues/338) · [#339](https://github.com/houta-higuchi/nexus/issues/339) |
| 32～35 | 审批、回填与清理 | [#340](https://github.com/houta-higuchi/nexus/issues/340) · [#341](https://github.com/houta-higuchi/nexus/issues/341) · [#342](https://github.com/houta-higuchi/nexus/issues/342) · [#343](https://github.com/houta-higuchi/nexus/issues/343) |
| 36～39 | 查询、关联与连续补全 | [#344](https://github.com/houta-higuchi/nexus/issues/344) · [#345](https://github.com/houta-higuchi/nexus/issues/345) · [#346](https://github.com/houta-higuchi/nexus/issues/346) · [#347](https://github.com/houta-higuchi/nexus/issues/347) |
| 40～42 | 消歧、同步与对账 | [#348](https://github.com/houta-higuchi/nexus/issues/348) · [#349](https://github.com/houta-higuchi/nexus/issues/349) · [#350](https://github.com/houta-higuchi/nexus/issues/350) |
| 43～45 | 资产盘点与字段治理 | [#351](https://github.com/houta-higuchi/nexus/issues/351) · [#352](https://github.com/houta-higuchi/nexus/issues/352) · [#353](https://github.com/houta-higuchi/nexus/issues/353) |
| 46～48 | 预演、推荐与报告 | [#354](https://github.com/houta-higuchi/nexus/issues/354) · [#355](https://github.com/houta-higuchi/nexus/issues/355) · [#356](https://github.com/houta-higuchi/nexus/issues/356) |

## 入口与退出条件

从隔离合成样本开始，每一阶段只开放通过[授权与资源复核](authorization.md)及[质量验证](evaluation.md)的能力。现有四用途、合成问答、受控统计和归档容量记录各有适用范围，不能代替识别验收。真实业务查询、跨部署可靠通知、企业资料和生产模型均须单独验证。未具备必要依赖的路径标为 BLOCKED。

各阶段均保留旧客户端行为与手动操作。可停止单个方案、能力或数据源，退回最后获准版本。关闭新增处理不删除历史数据。对已发生的业务影响另行预览和补偿。
