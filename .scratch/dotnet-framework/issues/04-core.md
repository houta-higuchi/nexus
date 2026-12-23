Status: ready-for-agent
Blocked by: 02

# 04 统一时间、ID 和纯技术解析

[正式规格](../spec.md) · [详细设计与共同交付要求](../design.md) · Q40–41、47、49、61 · [前置 02](02-architecture.md)

## Nexus.Core 与模块装配入口

**现有入口**　NexusIamDomainModule，SessionManager，Application/Authentication/BrowserInfo.cs，LoginHandler。

Core 保持纯 .NET，装配放入消费模块。统一 TimeProvider 与 UTC 设置，普通实体接入适用的 ID 生成器。抽取无 Web 依赖的浏览器解析，保留两个调用方各自回退文案。

**验收示例**　替换测试时钟后精确推进至会话过期边界。

## 技术约束与不涉及范围

技术组件不依赖业务程序集，时钟默认注册允许测试替换。

**不涉及范围**　替换协议密钥、令牌、业务期限或把解析库绑定到 Web。

## 验收条件

- [ ] Unit Test 覆盖空 UA、Edge 与 Chrome、30 分钟空闲和 8 小时总期限。
- [ ] Static Analysis 验证 Core 无 ABP、Web、EF 或业务引用，Integration Test 验证时钟替换不被默认注册覆盖。
- [ ] 按共同交付约定验证受影响项目，更新文档和变更记录，在下方记录实际命令、结果、跳过项和集成提交。

## Comments
