Status: ready-for-agent
Blocked by: 01

# 03 采集端安全与横向扩容

## 交付内容

部署人员通过统一写入地址扩展到两个 Collector，在生产配置中验证服务身份并隔离环境。交付单机向多采集实例和存储分片演进及回退指南。

[规格](../spec.md)用户故事 29、33、34。对应[验收标准](../../../docs/framework/observability/acceptance.md) A08。

## 验收条件

- [ ] Integration Test　使用隔离证书和测试身份，受信服务经 TLS 成功写入。无身份、无效身份和仅获测试环境授权的请求均无法写入生产模拟环境。
- [ ] Integration Test　向统一入口发送可识别的固定负载，确认两个 Collector 均实际接收数据。按同一时间窗回查，计数总量一致且日志和追踪无重复或遗漏。
- [ ] Integration Test　缩回单 Collector 后以原入口发送新样本，仍可查到新数据，无需改变应用发布物。
- [ ] Static Analysis　检查生产配置未暴露可绕过鉴权的写入端口或存储端口，凭据外部注入。扩容说明区分分片、副本与尚待验证的 Core 多副本行为。

## Comments
