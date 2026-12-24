Status: ready-for-agent
Blocked by: None

# 02 Nexus.Observability 首次接入

## 交付内容

普通 Web 宿主启用监测后，一次请求在隔离 OTLP 接收端留下可关联的追踪、日志和指标。提供通用注册和原生诊断源接入示例，供其他工单复用。远程导出默认关闭。

[规格](../spec.md)用户故事 17、18、19、20、21、22、26、28、45、46。对应[验收标准](../../../docs/framework/observability/acceptance.md) A01、A02、A06。

## 验收条件

- [ ] Unit Test　验证开关、采样比例、日志等级、指标周期及配置覆盖顺序。启用且配置非法时仅提示键名，重启后按新快照生效。
- [ ] Integration Test　普通和特殊管道均可装配一次，Worker 或控制台可选注册。不配置时无远程连接且保留控制台日志，不强制启用 Nacos。
- [ ] Integration Test　隔离接收端能读到原生自定义操作、计数和结构化日志，含正确命名空间、服务、版本、环境和实例标识。关闭任一信号不影响其他信号。
- [ ] Integration Test　检查出站三类信号的名称、属性、事件及正文，白名单外的测试秘密和高基数指标标签未被导出。
- [ ] Static Analysis　架构检查拒绝 Framework 反向引用、循环依赖及业务模块直接依赖采集包或厂商 SDK。用负例证明检查生效。
- [ ] Build Verification　还原并构建解决方案，发布受影响的 Web 宿主。

## Comments
