# 0016 统一 Data Protection 装配

## 背景与基线

[工单 15](../../../../.scratch/dotnet-framework/issues/15-data-protection.md) 对应 Q58、Q61。已核对结构收口 b067117、main ac45f34、03 d4256ee 与 04 f128dc2 的集成 4b4f23f 和验收记录 bd1d82d。从 nexus-framework-integration 的 89fc3cd 建树。

两个宿主各自读取 KeyDirectory、KeyCertificate、KeyCertificatePassword，将密钥环保存在受限目录并用 PFX 加密。认证中心的应用名为 Nexus.AuthServer，网关使用 Nexus.WebGateway.<站点>。BFF 票据按 Nexus.Bff.Ticket 和客户端 ID 保护。Testing 认证中心使用临时密钥，网关可注入共享临时提供程序以测试多副本。

## 内容与范围

提取 Data Protection 配置、启动校验、证书加载、文件持久化与 Testing 替换入口。宿主决定应用名及共享边界。先用旧装配生成真实票据，核验相同配置可读、跨站点和应用不可读。通过公开注册入口验证缺失配置、证书错误和失败诊断。接入两个宿主后复验临时密钥与持久化隔离，再删除网关重复实现。同步项目和使用文档。

## 不涉及范围

不修改 OIDC 签名或加密证书、认证协议、Cookie、BFF 票据格式、Redis 读写、数据库、部署拓扑和密钥共享范围。

## 影响分析

新增 Nexus.DataProtection 与 Nexus.DataProtection.Tests。技术库依赖 Microsoft.AspNetCore.App 共享框架，测试沿用已有 xUnit 与测试 SDK。AuthServer、WebGateway 直接引用技术库，无新增 NuGet 版本和 ABP 模块依赖。IAM 集成测试验证真实宿主。回退本单时恢复两处装配和网关 Testing 提供程序，原密钥目录和证书继续使用。

## 最终实施结果

[Nexus.DataProtection](../../../../aspnet-core/framework/src/Nexus.DataProtection/README.md) 保留原配置键，支持 Nexus:DataProtection 分项覆盖及注册回调。除 Testing 外，注册时校验目录、PFX、密码和 RSA 私钥，失败只报告配置键。Testing 仅使用临时提供程序，注入同一实例时仍按应用名隔离。两个宿主改用统一注册，网关原 TestKeyProvider 已移除。OIDC 证书仍由认证中心加载。

使用临时生成的 PFX、文件密钥环、旧版装配及 TestServer 实际宿主验证旧登录 Cookie 与 BFF 票据。组件测试 6 项、真实宿主测试 4 项、通用架构检查 121 项通过，33 个项目构建 0 警告、0 错误。移除旧实现后复验 3 项非容器 IAM 架构约束及 2 项宿主票据测试，5 项通过。原 IAM 架构过滤器包含 Docker 数据库用例，本单仅复验相关非容器场景。API 描述、浏览器和全量回归由 19 执行。命令及分轮结果见[工单记录](../../../../.scratch/dotnet-framework/issues/15-data-protection.md#comments)。
