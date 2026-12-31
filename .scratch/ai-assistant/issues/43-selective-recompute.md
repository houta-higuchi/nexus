Status: ready-for-agent
Blocked by: 42

# 43: 计算修复与增量重算

**What to build**

可修复错误限次重试，条件变化只重算受影响结果。

Phase 4 · 规格用户故事 71、72 · 验收 T22

**不涉及范围**　无限重试、调整业务口径或自动放宽执行权限。

## 验收条件

- [x] Unit Test · 对语法与类型错误按配置上限修复并计入总预算，权限失败、隔离异常和口径不明不自动重试。
- [x] Integration Test · 修改一个筛选条件后核对执行计数，仅重算依赖该条件的结果和图表，未变输入复用有效产物。
- [x] Integration Test · 改变输入版本、指纹或访问范围后不复用旧产物，重启后仅从已登记资源恢复。修复超限返回失败及可核实进度。

## 实施约束

实施前登记变更，跨模块仅依赖公开契约。同步更新受影响文档，验证相关构建、静态检查及自动化测试。

## Comments

基线 `8a176f8`。见[实施记录及复现命令](../../../docs/ai/assistant/changes/0047-43-selective-recompute.md)和[条件重算说明](../../../docs/ai/sandbox/design.md)。

构建后在 nodejs 设置 ANALYSIS_TEST_IMAGE，运行 `node --test --test-isolation=none modules/assistant/core/test/analysis.test.mjs services/ai-api/test/temperature-analysis.test.mjs`。3 项单元测试和 10 项 HTTP 集成测试通过。独立开发容器依次触发语法、类型错误，第二次修复成功。双区间首次执行 2 次，改变一个结束日累计 3 次，同参重提仍为 3 次。限额失败后新进程只复用已登记的首份结果与图表，剩余部分用 1 次调用完成。输入版本、解析指纹、权限集合或主体改变均触发重算。

勾选仅对应隔离合成环境。真实 IAM 委派和 File 按授权冻结版本清单联调仍为 **BLOCKED**，生产动态分析保持关闭。
