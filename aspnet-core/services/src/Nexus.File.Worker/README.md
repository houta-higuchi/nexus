# Nexus.File.Worker

独立的 .NET Generic Host，装配 [周期调度](../../../framework/src/Nexus.BackgroundWorkers/README.md)、应用、持久化和存储适配模块。任务处理器由工单 06 接入。启动不执行迁移，不提供 HTTP 端点。

在 aspnet-core 下先执行 [File 迁移](../Nexus.DbMigrator/README.md)，配置与 API 相同的 `ConnectionStrings__File`，再执行 `dotnet run --project services/src/Nexus.File.Worker`。可按 [Nacos 配置](../../../framework/src/Nexus.Configuration.Nacos/README.md) 指定独立 Data ID，重启后生效。
