# File 上传与存储验收矩阵

## 上海内网接入腾讯云 COS

[COS 接入规格](cos-spec.md) · [父工单 #12](https://github.com/houta-higuchi/nexus/issues/12) · [Nexus 看板](https://github.com/users/houta-higuchi/projects/2) · [拆分记录](changes/0022-cos-tickets.md)

编号沿用 file-cos 功能内序号。用户故事和验收编号对应规格中的 User Stories 和 Testing Decisions。GitHub 子工单维护直接前置、进度和验收证据。

| 阶段 | 工单 | 用户故事 | 验收编号 |
| --- | --- | --- | --- |
| 首次读写与授权 | [01 · 登记 COS 实例并完成首次读写 #293](https://github.com/houta-higuchi/nexus/issues/293) | 1–5、7–9 | T01、T02 小文件、T08、T09 |
| 首次读写与授权 | [02 · 验证网关与服务直调的授权边界 #294](https://github.com/houta-higuchi/nexus/issues/294) | 2、7–9、21 | T04、T08、T09 |
| 传输与恢复 | [03 · 分片续传与失败重试 #295](https://github.com/houta-higuchi/nexus/issues/295) | 9–11、15–17、21 | T02、T03、T09 |
| 传输与恢复 | [04 · 跨实例版本读取与回退 #296](https://github.com/houta-higuchi/nexus/issues/296) | 12–14、17–18 | T05、T09 |
| 传输与恢复 | [05 · 取消上传与安全回收 #297](https://github.com/houta-higuchi/nexus/issues/297) | 7、19–21 | T06、T09 |
| 内网首次实测 | [06 · 上海内网首次实测 #298](https://github.com/houta-higuchi/nexus/issues/298) | 1、4、6–7、16 | T07 首次实测、T08、T09 |
| 完整验收 | [07 · 上海 COS 全流程验收 #299](https://github.com/houta-higuchi/nexus/issues/299) | 1–21 | T01–T09 汇总，T07 完整实测 |

首次实测可与传输及恢复工作并行，优先验证真实 COS 的写入冲突保护和两个宿主的内网对端。缺少上海隔离环境、受限身份或专用测试空间时，T07 记为 BLOCKED。完整验收不自动切换生产。
