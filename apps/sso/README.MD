# 统一登录

按[前端说明](../README.md)安装、检查类型和构建。将 dist 作为 [AuthServer](../../aspnet-core/services/Nexus.AuthServer/README.md) 的静态资源目录，通过 /login 访问。页面读取 /auth/context 后提交凭据和 CSRF 请求头。与 IAM 联调见 [WebGateway](../../aspnet-core/gateways/Nexus.WebGateway/README.md)。

登录后访问同源 /profile 进入个人中心，查看用户名，修改姓名、邮箱、手机号或密码。清空邮箱或手机号可移除该联系方式。改密需输入当前密码，成功后保留当前浏览器并撤销其他统一会话。接口说明见 [AuthServer 个人中心](../../aspnet-core/services/Nexus.AuthServer/README.md#个人中心)。
