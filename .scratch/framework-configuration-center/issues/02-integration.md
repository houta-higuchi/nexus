Status: ready-for-agent
Blocked by: None

# 02 用真实 Nacos 验证 IAM API 审计清理

按[规格](../spec.md)和[实施记录](../../../docs/framework/configuration-center/changes/0002-implementation.md)约定，通过 Testcontainers 启动固定版本、启用鉴权的 Nacos 与隔离 PostgreSQL。区分发布与运行身份。复用 IamHost.CreateAsync 和 TestServer，在 IAM 集成工程维护夹具、场景、必要测试依赖和测试 README，记录镜像版本与复现命令。

## 不涉及范围

不改生产项目和受控端点测试。不以另建应用、显式注入审计天数或模拟服务替代真实成功路径。

## 验收条件

- [ ] Integration Test A1 仅目标文档设为 7，同一宿主的键、配置节、Options 读到 7。从该宿主作用域调用既有清理契约，同一时点验证保留 6 天前记录、清除 8 天前记录。
- [ ] Integration Test A3 分别置入其他命名空间、分组和 Data ID 的干扰值，验证精确读取，删除目标后启动失败。
- [ ] Integration Test A6 发布 14 后断开服务，原实例仍读到 7，恢复连接并重启后读到 14。
- [ ] 与工单 01 整合后复验以上场景及原有审计集成测试。

## Comments
