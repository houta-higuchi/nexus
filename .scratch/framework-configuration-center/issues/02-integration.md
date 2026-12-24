Status: ready-for-agent
Blocked by: None

# 02 用真实 Nacos 验证 IAM API 审计清理

按[规格](../spec.md)和[实施记录](../../../docs/framework/configuration-center/changes/0002-implementation.md)约定，通过 Testcontainers 启动固定版本、启用鉴权的 Nacos 与隔离 PostgreSQL。区分发布与运行身份。复用 IamHost.CreateAsync 和 TestServer，在 IAM 集成工程维护夹具、场景、必要测试依赖和测试 README，记录镜像版本与复现命令。

## 不涉及范围

不改生产项目和受控端点测试。不以另建应用、显式注入审计天数或模拟服务替代真实成功路径。

## 验收条件

- [x] Integration Test A1 仅目标文档设为 7，同一宿主的键、配置节、Options 读到 7。从该宿主作用域调用既有清理契约，同一时点验证保留 6 天前记录、清除 8 天前记录。
- [x] Integration Test A3 分别置入其他命名空间、分组和 Data ID 的干扰值，验证精确读取，删除目标后启动失败。
- [x] Integration Test A6 发布 14 后断开服务，原实例仍读到 7，恢复连接并重启后读到 14。
- [x] 与工单 01 整合后复验以上场景及原有审计集成测试。

## 最终验证

2026-12-24 主线验证通过。3 项真实 Nacos 测试和原有审计测试均通过，测试容器正常清理，命令退出码为 0。

### 此前的集成验证

**BLOCKED**　A1、A3、A6 的业务断言已在真实 Nacos 上通过。该轮 PostgreSQL 容器清理失败，整轮退出码为 1。清理修正后，复验在启动 Testcontainers 资源回收容器时被 Docker API 超时阻断，尚未取得包含清理在内的成功回归结果。

## Comments

- 从集成分支 `bc48101` 开工。新增共享断言 `5152313`，在原宿主用同一清理时点验证 7 天断言失败（两条均保留），90 天断言通过。随后合入工单 01、03 和审查修正 `2641b5f`。使用已有 Testcontainers 依赖，未改生产、数据库结构或受控端点测试。
- 固定镜像 `nacos/nacos-server:v3.2.4`，Docker Hub 索引摘要 `sha256:1c191c30c8cd5ff2a72bf576555dbaa57a616378c55168651a74aefadedf7708`。隔离实例实测匿名读取及只读账号删除均返回 HTTP 403，授权读取为 HTTP 200，`code=0`、`data.resultCode=200`、`data.errorCode=0`。实测删除成功后客户端可能短暂读到旧值，因此夹具先等发布或删除对客户端可见，再启动宿主。
- 本机 Docker 高负载下，2、6、25 分钟的容器启动等待均曾超时。25 分钟那轮同时运行原有审计和架构检查，86 项通过，1 项浏览器审计跳过，3 项 Nacos 场景在就绪阶段失败。后续复现内置 Derby 首次建表连接超时，以及 HTTP 端口已映射而服务未就绪时单次请求触发默认 100 秒超时。夹具改用独立 tmpfs、调整 Derby 和测试调用时限，按总预算探测就绪并检测容器退出。具体测试参数见[测试说明](../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/README.md)。
- 在 `aspnet-core/` 下执行 `NEXUS_NACOS_WAIT_MINUTES=45 DOTNET_PROCESSOR_COUNT=1 dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~NacosIntegrationTests' --logger 'console;verbosity=normal'`。A1、A3、A6 全部通过，分别用时 1 分 49 秒、19 秒、51 秒。A1 同时验证匿名读取与只读账号删除均被拒绝。此轮仅测试类清理失败，故命令退出码为 1，不作为整轮通过证据。
- 清理失败时 Docker 已向 PostgreSQL 发送停机信号，但进程仍处于不可中断等待，强制删除返回 HTTP 500。确认退出后已移除容器与数据卷，按会话标签核对无遗留。本组 PostgreSQL 改用 tmpfs，延长优雅停机时间并等待实际退出后执行 `DisposeAsync`，Nacos 和 PostgreSQL 分别在 `finally` 中释放。其余 IAM 测试的数据库装配不变。
- 2026-12-24 在 `46c4ee0` 上构建 IAM 集成工程，0 警告、0 错误。同步集成分支 `3e264d8` 后源码未变。上一轮三个场景的成功断言及清理失败日志位于本机 `/private/tmp/nexus-02-only3.log`。
- 02:00 在 `aspnet-core/` 下执行以下命令复验。最终日志位于本机 `/private/tmp/nexus-02-final.log`，TRX 位于 `/private/tmp/nexus-02-final/`。本轮 3 项均报错，错误发生在 `ResourceReaper.GetAndStartNewAsync` 调用 Docker 启动 Ryuk 时，未进入 Nacos 场景。02:08 至 02:10 通过 Docker Unix 套接字请求 `/_ping`，连续 4 次等待 12 秒均超时。Docker 恢复后需重跑并确认容器清理及进程退出码。

```sh
NEXUS_NACOS_WAIT_MINUTES=45 DOTNET_PROCESSOR_COUNT=1 VSTEST_CONNECTION_TIMEOUT=300 \
  dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 \
  --filter 'FullyQualifiedName~NacosIntegrationTests' --logger 'console;verbosity=normal' \
  --logger trx --results-directory /private/tmp/nexus-02-final -- RunConfiguration.TestSessionTimeout=5400000
```
- 2026-12-24 [主线合并验证](../../../docs/framework/configuration-center/changes/0004-main.md)通过。3 项真实 Nacos 测试和原有审计测试均通过，测试容器正常清理，命令退出码为 0。
