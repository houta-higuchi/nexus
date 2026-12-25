# 本地页区解析进程

[工单 21](../../docs/ai/assistant/changes/0025-21-page-reader.md)沿用[解析实验](../../docs/ai/knowledge/probe.md)的 PyMuPDF 1.26.5。仅在隔离环境使用合成样本。依赖 Python 3.13、uv 与本机 Tesseract 的 eng 和 chi_sim 数据。进入本目录执行以下命令，语言包路径按本机调整。

```sh
uv sync --frozen
export TESSDATA_PREFIX=/usr/local/share/tessdata
export NEXUS_PAGE_READER="$PWD"
uv run --frozen python -m compileall -q reader.py sample.py test_reader.py
uv run --frozen python -m unittest -v
.venv/bin/python -I sample.py pdf | .venv/bin/python -I reader.py application/pdf > /dev/null
```

## 单次进程契约

[Knowledge Worker](../../nodejs/modules/knowledge/core/src/pages.ts)核对授权和文件版本后，使用固定解释器和脚本启动独立进程。唯一参数是 MIME 类型，标准输入为一个文件的原始字节。接受 application/pdf、image/png、image/jpeg。成功时标准输出为 JSON 页面数组，顺序即从 1 开始的物理页序，图片视作一页。失败退出码非零，不写正文和堆栈。版本、共享范围和持久化由 Node 负责。

- 每页含 preview 和 blocks。preview 为实际页的 PNG 预览，以 Base64 编码，长边至多 1600 像素。每块含 text、method 和可选 rect。method 为 text 或 ocr。rect 为旋转显示后以左上角为原点的左、上、右、下四个比例值，缺省时只能定位整页。
- Worker 限制输入 16 MiB、输出 16 MiB 和单进程 20 秒，取消时终止子进程。最多 128 页，每页检查嵌图累计 1600 万像素和 512 行，单行至多 1024 个字符，预览编码合计至多 12 MiB。
- 无外发、宏执行或 URL 参数。上述上限不能保证对恶意 PDF 的内部展开和峰值内存实现硬隔离。生产接入前仍需资源隔离及依赖审查。详见[处理限制](../../docs/ai/knowledge/processing.md)。

## 隔离样本

执行 `.venv/bin/python -I sample.py bundle` 可一次生成回环演示所需样本。标准输出是以 `文件标识/版本` 为键、原文件 Base64 为值的 JSON 对象。包含图文手册 PDF 的 v2、v3、v4，受限手册 PDF 的 v3 和两种图片。Worker 启动时准备样本，领取任务后仍按版本与权限取原始字节并启动上述解析进程。原有单样本命令保持可用。
