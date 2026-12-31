Status: ready-for-agent
Blocked by: 06, 09

# 41: 隔离分析工具

**What to build**

仅允许显式输入，离线执行，超限终止且跨任务隔离。

Phase 4 · 规格用户故事 68、69 · 验收 T21

**不涉及范围**　生产通用 Shell、任意软件安装和向普通 Worker 下放容器权限。

## 验收条件

- [x] Integration Test · 仅显式授权输入能进入独立 Runner，输入只读、无外网、无服务凭据和宿主数据，其他执行无法读取临时目录。
- [x] Integration Test · 用合成任务分别触发时间、CPU、内存、进程、磁盘、输出和并发限制，核对终止原因与清理。取消或异常退出后资源回收。
- [x] Integration Test · 按预构建镜像运行受控分析，校验导出路径、类型、大小和结构，拒绝越界输出。隔离条件不满足时动态工具不可用。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `c05d68e`。按[开发说明](../../../fast-api/runner-probe/README.md)构建专用镜像，运行 `python3 -m unittest -v test_analysis` 和设置 `ANALYSIS_TEST_IMAGE` 的 `node --test modules/tool/core/test/analysis.test.mjs`，分别通过 5、4 项。实测显式选表、离线只读、临时区隔离、七种限额、故障回收、导出拒绝及错误镜像关闭。受影响 Node 包构建、类型、依赖与测试通过，跳过项详见[实施记录](../../../docs/ai/assistant/changes/0045-41-isolated-analysis.md)。仅验证独立开发 Docker 和合成输入。真实身份、生产内核隔离和控制端崩溃回收未验证，生产入口保持关闭。
