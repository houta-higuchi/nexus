# 统一登录

按[前端说明](../README.md)安装、检查类型和构建。将 dist 作为 [AuthServer](../../aspnet-core/services/Nexus.AuthServer/README.md) 的静态资源目录，通过 /login 访问。页面读取 /auth/context 后提交凭据和 CSRF 请求头。与 IAM 联调见 [WebGateway](../../aspnet-core/gateways/Nexus.WebGateway/README.md)。
