# 指定文件版本的表格问答

[文件等待流程](processing.md) · [引用验证](../assistant/evidence.md) · [隔离测试记录](../assistant/changes/0027-23-table-evidence.md)

## 从合成文件核对两条记录

按[助手说明](../../../apps/ai-assistant/README.md)启动带临时数据库的 `file-wait` 演示。在合成来源选择压力表 v2 和测量明细 v7，登录林舟，提问“E001 读数？”。等待时运行一次[后端的独立 Worker](../../../nodejs/README.md)。点击两条陈述旁的编号核对下表。再问“E003 读数？”，再次运行 Worker。

| 文件 | 位置 | 核对事项 |
| --- | --- | --- |
| [压力表 v2](../../../nodejs/services/ai-api/test/pressure.xlsx) | 压力 A5:D5 | 第 3 行隐藏，第 4 行留空。原始读数 75.5 kPa，双倍值缓存过期 |
| [测量明细 v7](../../../nodejs/services/ai-api/test/file-wait.mjs) | CSV 第 4 行第 1 至 3 列 | 前一条记录的引号内有换行。读数为 76.2 kPa |
| 压力表 v2 | 压力 A6:D6 | E003 的双倍值缓存缺失 |

阅读器高亮经核验的行摘录，位置来自授权的固定版本。真实 File 预览、下载和 IAM 联调仍为 BLOCKED。合成工作簿由 XlsxWriter 3.2.9 生成，只有封面和压力两个工作表。

## 解析与计算输入

[Knowledge 公开入口](../../../nodejs/modules/knowledge/core/src/table.ts)提供以下能力。宿主用 `openFileProcessing` 装配 `tableParser`，通过 `createFileReads` 绑定 `findTableRow`。仅在获准的 Worker 读取本次指定版本，授权和等待规则不变。

- `tableParser.parse(input, signal)` 接受 CSV 或 XLSX 字节，输出可按 JSON 保存的结构。解析指纹包含修订、内容类型和原文件。CSV 以首条记录为表头，默认 UTF-8，可按 BOM 识别 UTF-16LE/BE，也可明确指定 GB18030 或 GBK。引号内换行保留，物理行从 1 开始。拒绝字段数不一致、无效编码。普通小数转数值，保留原文、前导零编号和 ISO 日期。
- [XLSX 解析器](../../../nodejs/modules/knowledge/core/src/xlsx.ts)保留工作表顺序、合并范围、隐藏状态、原始地址、类型、值和数字格式。简单表格取首个至少两格非空的行作为列标题，单列表回退到首行。合并标题保留在原工作表。按工作簿日期系统解码，不推断业务时区。表头括号内的单位随列返回，独立单位列按原字段保留。
- `tableRows(document)` 逐行返回文件、版本、解析标识、工作表、原始起止行和带列号的单元格，含隐藏标志。用于后续分析的值取 `cell.value`，保留空值和可靠性。原始公式和缓存留在解析结果。沿用[格式实验](probe.md)，仅复算同一行 B 列的普通数字乘 2。缓存一致才交付复算值。缺失、不同、其他表达式分别显示缺失、过期、未核验并排除数值。不得用缓存补齐缺行。
- `findTableRow` 按 E 加三位数字及可选的“读数”“记录”“数据”查找唯一可见记录。跳过隐藏表、行、列。歧义、未命中或摘录超出 1024 字符不返回来源。只把匹配的字段和可靠性提示送到回答链路。大型 CSV 直接过滤，不逐行向量化。

合成适配器在内存中处理。输入与 ZIP 展开预算分别为 16 MiB，工作簿最多 64 张表，XML 元素合计上限 30 万，CSV 最多 1024 列、210 万个字段。只读取工作簿及本地表结构所需条目，拒绝宏项目、DTD、数组公式和数据表公式，不取外部数据。复杂多级表头、任意样式和公式、超大明细流式入库、真实业务口径及覆盖率仍未验证。合成样本不能证明一般 Office 兼容性。

## 日温度样本

[隔离计算](../sandbox/design.md)通过 `dailyTemperatures(source, { device, start, endExclusive }, signal, renew)` 读取稳定清单和每个指定版本的解析结果。返回清单、计算条件和按日期排列的源行。有效日保留百分之一摄氏度整数，缺行和不可信公式均返回空值，后者可查原位置与可靠性。权限被拒绝时返回 `undefined`，清单或数据不可靠时返回 `null`。不接受缺页清单、重复日或错误单位作为计算输入。此例沿用开发 Runner 的小表 JSON 协议，限定 366 日，未验证大表 Parquet 管道。
