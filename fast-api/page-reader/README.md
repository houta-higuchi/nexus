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

- 每页含 preview、blocks 和 coverage。preview 为实际页的 PNG 预览，以 Base64 编码，长边至多 1600 像素。每块含 text、method 和可选 rect。method 为 text 或 ocr。rect 为旋转显示后以左上角为原点的左、上、右、下四个比例值，缺省时只能定位整页。
- PDF 使用文字层，拒绝 OCR 块、替换字符和无法稳定定位的文字。coverage 表示本页观察到的缺口。none 表示未检测到缺口，graphics 表示嵌图或矢量图形，scan 表示有图片但没有可用文字，unreliable 表示剔除了不可靠的文字。图形与文字异常并存时优先提示图形。这里只识别结构，不判断图意、照片类别或装饰用途。调用端验证覆盖字段与区域，整份 PDF 没有可用文字时返回 unsupported。
- 启动脚本不接受 PDF 的 OCR 开关。独立 PNG/JPEG 和 Python 专项测试中的显式 `ocr_probe=True` 保留原隔离 OCR 验证。
- Worker 限制输入 16 MiB、输出 16 MiB 和单进程 20 秒，取消时终止子进程。最多 128 页，每页检查嵌图累计 1600 万像素和 512 行，单行至多 1024 个字符，预览编码合计至多 12 MiB。
- 无外发、宏执行或 URL 参数。上述上限不能保证对恶意 PDF 的内部展开和峰值内存实现硬隔离。生产接入前仍需资源隔离及依赖审查。详见[处理限制](../../docs/ai/knowledge/processing.md)。

## 隔离样本

执行 `.venv/bin/python -I sample.py bundle` 可一次生成回环演示所需样本。标准输出是以 `文件标识/版本` 为键、原文件 Base64 为值的 JSON 对象。包含图文手册 PDF 的 v1 至 v5，受限手册 PDF 的 v3、两种图片和五份 v3 合成 PDF。可单独执行 `.venv/bin/python -I sample.py drawing` 输出图纸样本，另有 logo、photo（以合成 JPEG 模拟设备照片）、partial（第 33 页为扫描页）和 scan（纯扫描）。Worker 启动时准备样本，领取任务后仍按版本与权限取原始字节并启动上述解析进程。原有单样本命令保持可用。

## 指定版 PDF

[指定版问答](../../docs/ai/assistant/file-answer.md#原版单页预览)在隔离环境使用两个互斥的调用。两者从标准输入读取不超过 16 MiB、至多 128 页的 PDF。两者均不使用 OCR。命令行参数由受信宿主固定。

- `.venv/bin/python -I reader.py pdf-text` 供 Knowledge 在问答任务中读取原版文字层，按物理页序返回 blocks 与 coverage，不生成或存储页图。
- `.venv/bin/python -I reader.py pdf-page 32` 供 File 在本次访问通过版本及预览授权后，单独渲染物理第 32 页。标准输出只含这一页的 PNG 二进制。页码从 1 开始，越界或格式错误失败，无原件回退。调用端限制 20 秒和 8 MiB 输出。

两个部署端分别准备可信脚本目录并按上方命令安装冻结依赖。不要把启动路径、任意解释器参数或页码交给模型和浏览器控制。

[指定文件 T16](../../docs/ai/assistant/changes/0095-milestone-t16.md)使用 bundle 中的 V2、V3、V4、V5，在第 32 页分别写入 E001 上限 60℃、75℃、80℃、55℃，同页保留 E002 的 85℃。无权干扰手册的 E001 为 95℃，还含完整问句「E001 上限是多少」。样本测试只核对输入和解析，版本许可与实际模型输入由真实站点联调验证。
