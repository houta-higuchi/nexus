# 0002 空环境初始化

- 背景与范围：落实工单 01 和 R11，空环境尚无后端工程。
- 变更内容：建立 .NET 解决方案、独立 EF Core 迁移与 ABP 初始化、开发 Compose、集成测试和运行说明。
- 影响分析：新增 PostgreSQL、Redis、ABP Identity、OpenIddict 和权限管理依赖。仅独立迁移程序修改数据库结构，凭据从环境注入。
- 不涉及范围：登录协议处理、网关、前端、管理接口和会话。
- 实施结果：新增独立迁移程序、共享 IAM 模块和初始迁移。业务宿主尚未落地，先验证仅初始化 ABP 模块仍有待执行迁移。九个权限名按首期功能定义，后续业务宿主应复用并补测。
- 在 aspnet-core 执行 dotnet build Nexus.slnx --no-restore 成功。dotnet test Nexus.slnx --no-restore 通过 1/1，覆盖 Redis Ping、PostgreSQL 迁移、管理员角色和权限定义、重跑后密码和客户端密钥轮换结果。Testcontainers 4.9 要求 Docker API 1.44，开发机仅支持 1.41，改用 3.10。
- docker compose -p nexus01 up -d 后 pg_isready 与 redis-cli ping 通过，执行 down 停止开发容器。SDK 10.0.107、ABP 10.7.1、EF 工具 10.0.10（运行时 10.0.11）。
