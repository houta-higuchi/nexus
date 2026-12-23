# 统一登录

按[前端说明](../README.md)安装、检查类型和构建。将 dist 作为 [AuthServer](../../aspnet-core/services/src/Nexus.AuthServer/README.md) 的静态资源目录，通过 /login 访问。页面读取 /auth/context 后提交凭据和 CSRF 请求头。与 IAM 联调见 [WebGateway](../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)。

直接打开根路径时，先调用同源 GET /auth/apps。未登录时显示登录表单，登录成功后返回根路径。门户按名称筛选应用，在新标签中打开登记首页。没有可用应用时请联系管理员。即使没有可用应用，也可点击「退出登录」结束当前浏览器的所有关联应用会话，其他设备仍保持登录。

登录后访问同源 /profile 进入个人中心，查看用户名，修改姓名、邮箱、手机号或密码。清空邮箱或手机号可移除该联系方式。改密需输入当前密码，成功后保留当前浏览器并撤销其他统一会话。接口说明见 [AuthServer 个人中心](../../aspnet-core/services/src/Nexus.AuthServer/README.md#个人中心)。

「在线设备」按浏览器会话显示设备、登录时间和最近活动，标出当前设备。点击「退出此设备」可结束另一个会话，更新列表时可用「刷新设备列表」。同一设备上的不同浏览器可能显示为多条记录。

## 近期登录

登录后在 /profile 个人中心查看本人最近 20 条登录结果，包含时间、应用、设备和 IP。失败原因仅对具备审计权限的管理人员开放。
