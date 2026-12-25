---
name: fault-check
description: 核对 E001 故障时段内的设备读数、超限规则与缺测范围。
---
使用 device_query 获取授权设备在提问时段的实测记录。
核对超限规则与预期采样数。仅从返回记录得出判断，缺测时说明限制，不推断故障原因。
需要复核时参考[检查清单](references/check.md)。
