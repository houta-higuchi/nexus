# 文档解析实验

仅限本地合成数据。需要 macOS 或 Linux、uv、Python 3.13 和本机 Tesseract 的 `eng.traineddata`。在本目录运行，按实际安装位置设置语言包目录。

```sh
export TESSDATA_PREFIX=/usr/local/share/tessdata
uv sync --frozen
uv run --frozen python -m compileall -q probe.py test_probe.py
uv run --frozen python -m unittest -v
```

测试生成临时文件，逐个启动解析子进程，输出来源、定位和资源指标，结束后删除样本。参见[实验基线与局限](../../../docs/ai/knowledge/probe.md)。不接收企业文件。
