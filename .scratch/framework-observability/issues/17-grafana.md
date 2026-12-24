Status: ready-for-agent
Blocked by: 06, 12, 13

# 17 Grafana 后端替换与回退验证

## 交付内容

使用同一份已发布的 .NET 宿主与模拟 Agent，运行 SigNoz、隔离 Grafana 技术栈、回退 SigNoz 三轮验证。仅切换采集路由或外部连接设置，保留跨端查询映射和回退说明。

[规格](../spec.md)用户故事 20、23、24、28、39、40、43、45、46、47、48。对应[验收标准](../../../docs/framework/observability/acceptance.md) R09。

## 验收条件

- [ ] Build Verification　只构建发布一次，记录镜像或发布文件摘要。切换和回退前后逐一比对，未重编译、替换程序集或安装厂商 SDK。
- [ ] Static Analysis　核对业务源码、包引用、埋点和 Framework 导出代码无切换差异，专属查询与字段映射仅在部署及测试适配层出现。
- [ ] Integration Test　在独立时间窗重放相同 IAM 与 AI 合成负载。第二轮阻断原后端，分别回查 Tempo、Loki 及指标存储，验证父子关系、日志关联、错误、计数、直方图和单位一致。
- [ ] Integration Test　核对循环次数、模型尝试、工具和用量，随机标识仅在本轮内部对应。两端无敏感标记，回退后原平台可查到新请求，切换验证期间不重复发送正式告警。

## Comments
