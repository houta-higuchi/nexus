Status: ready-for-agent
Blocked by: None

# 03 验证架构与浏览器边界并补充部署说明

按[规格](../spec.md)和[实施记录](../../../docs/framework/configuration-center/changes/0002-implementation.md)约定，扩展现有架构检查，提供可复现的产物验证脚本与部署文档。说明服务资源命名、JSON、只读身份、环境变量、覆盖顺序、重启验证、回退和 Kubernetes 注入方式。

## 不涉及范围

不改前端运行逻辑、IAM API 实现、真实服务夹具或项目 README，不部署生产资源。

## 验收条件

- [ ] Static Analysis A7 核对解决方案、项目引用、ABP 模块依赖及 README，验证 Framework 不依赖 IAM，业务层不引入 Nacos。核对公开路由、前端依赖和部署变量映射，禁止浏览器直接接入或经通用接口获取配置。
- [ ] Build Verification A8 构建解决方案并发布 IAM API，检查部署示例不含真实凭据。使用测试标记检查浏览器可下载产物中没有地址、凭据或原始配置。
- [ ] 与工单 01、02 整合后复验架构检查及产物，记录实际命令与结果。

## Comments
