# Nexus.File.HttpApi.Host

通过 [DbMigrator](../Nexus.DbMigrator/README.md) 迁移独立数据库。为宿主配置 `ConnectionStrings__File`。可按 [Nacos 启动配置](../../../framework/src/Nexus.Configuration.Nacos/README.md) 使用独立 Data ID，重启后生效。

在 aspnet-core 执行 `dotnet run --project services/src/Nexus.File.HttpApi.Host`。通过 `GET /health` 检查进程存活。启动不执行迁移，健康检查不探测数据库。
