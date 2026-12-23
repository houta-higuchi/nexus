Status: ready-for-agent
Blocked by: 13, 14, 15, 16

# 17 IAM 与宿主联合兼容性复验

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q7、14、23、33、35、75–76 · [前置 13](13-http-api.md) · [前置 14](14-redis.md) · [前置 15](15-data-protection.md) · [前置 16](16-workers.md)

## IAM、认证中心、迁移器与网关

**现有入口**　IAM IntegrationTests，AuthServer、WebGateway、IAM Host、DbMigrator，基线工单 01。

合并验证各工单已接入的行为，对照基线列出差异，清除遗漏的重复装配。修复受影响 README 和运行脚本，保留数据库模型和站点配置。

**验收示例**　拒绝访问时可按响应关联 ID 查到相应审计。

## 技术约束与不涉及范围

按 01 的基线逐项解释差异并保留可回退提交。

**不涉及范围**　新增业务功能、调整已发布契约或部署拓扑。

## 验收条件

- [ ] Integration Test 登录、刷新、权限撤销、并发会话、强制退出、客户端轮换、协议状态、两站点隔离与审计次数通过。
- [ ] Static Analysis 检查框架无 IAM 引用和无重复装配，Build Verification 发布全部受影响宿主。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
