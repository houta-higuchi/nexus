Status: ready-for-agent
Blocked by: None

# 06: 隔离计算实验

**What to build**

独立开发 Runner 验证离线计算、超限终止与清理。

Phase 0 · 规格用户故事 68、69、80 · 验收 T05

**不涉及范围**　生产执行许可、连接企业存储或开放任意 Shell。

## 验收条件

- [x] Integration Test · 在独立开发 Runner 以合成表执行离线汇总，结果与已知总数一致，输入只读且环境没有服务凭据与外网。
- [x] Integration Test · 触发时间、内存与输出限额，任务被中止并返回明确原因，后续任务可正常执行。
- [x] Integration Test · 分别在成功、异常退出和强制中止后检查目录回收与跨任务不可见性，记录 Docker 原型限制和生产隔离候选的待验证项。

## 实施约束

实施前登记变更，遵守仓库的模块边界和验证规范。仅用隔离合成资料。记录环境版本、复现输入、实际观测、失败条件及推荐路径。原型结果不能替代生产验收。

## Comments

基线 `569b4f3`。见[实施记录](../../../docs/ai/assistant/changes/0010-06-runner.md)和[复现输入与环境](../../../fast-api/runner-probe/README.md)。在 `fast-api/runner-probe/` 执行以下命令。

```sh
DOCKER_BUILDKIT=0 docker build --network=none -t nexus-runner-probe:dev .
python3 -m compileall -q runner.py workload.py test_runner.py
python3 -m unittest -v
```

构建、编译和 3 项集成测试通过，均无跳过。9 次任务执行后无残留容器。只读离线汇总为 42，三个限额均能中止任务并区分原因，异常和中止后的任务均可从空目录继续。只覆盖 T05 的 Runner 原型，生产隔离仍待 T21 验证。
