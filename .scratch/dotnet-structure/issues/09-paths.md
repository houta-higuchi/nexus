Status: ready-for-agent
Blocked by: 08

# 09 迁移技术项目路径与测试布局

按[实施计划](../spec.md)的共同要求执行。分别迁移 framework、gateways、services 下的生产项目到 src，独立测试到 test。按业务整理 IAM 测试与夹具。同步解决方案、项目引用、启动命令、部署脚本、测试查找路径、资源复制和文档。

## 不涉及范围

修改站点配置、网关隔离策略、部署拓扑，创建空测试工程。

## 验收条件

- [ ] Static Analysis 检查活动配置、脚本及文档中的失效路径，历史记录和 ADR 原样保留。
- [ ] Build Verification 验证解决方案和各宿主发布。Integration Test 验证真实宿主启动、网关两站点、迁移入口及测试资源加载。

## Comments
