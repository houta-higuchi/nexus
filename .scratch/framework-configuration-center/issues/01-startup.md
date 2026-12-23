Status: ready-for-agent
Blocked by: None

# 01 接入 Framework 配置源与 IAM API 启动入口

按[规格](../spec.md)和[实施记录](../../../docs/framework/configuration-center/changes/0002-implementation.md)的引导参数与优先级约定，新增独立 Framework 项目，更新解决方案、IAM API 宿主、相关 README 和受控端点测试。保留宿主显式测试配置注入，首次消费配置和装配 ABP 前完成加载。说明无密钥接入、验证和回退。

## 不涉及范围

不改业务规则、其他宿主、测试工程依赖、真实 Nacos 夹具或架构检查。

## 验收条件

- [ ] Integration Test A2 关闭及省略开关时启动成功、请求数为零，验证默认保留 90 天。
- [ ] Integration Test A4 逐项撤销覆盖并重启，依次得到 28、21、14、7、30，缺键不影响其余远程值。
- [ ] Integration Test A5 覆盖参数缺失、认证与权限、总超时、取消、远程错误、空或非法正文、重复键、远程引导节。验证失败时不启动且日志和异常无敏感标记。
- [ ] Integration Test A6 远程从 7 改为 14 并断开后，原实例继续读到 7，恢复重启后读到 14。
- [ ] Build Verification 构建解决方案，整合后复验宿主、授权与审计回归。

## Comments
