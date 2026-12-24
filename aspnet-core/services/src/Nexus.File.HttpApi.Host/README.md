# Nexus.File.HttpApi.Host

通过 [DbMigrator](../Nexus.DbMigrator/README.md) 迁移独立数据库。为宿主配置 `ConnectionStrings__File`。可按 [Nacos 启动配置](../../../framework/src/Nexus.Configuration.Nacos/README.md) 使用独立 Data ID，重启后生效。

在 aspnet-core 执行 `dotnet run --project services/src/Nexus.File.HttpApi.Host`。通过 `GET /health` 检查进程存活。启动不执行迁移，健康检查不探测数据库。

## 磁盘普通上传联调

在独立测试环境执行 [File 迁移](../Nexus.DbMigrator/README.md#file-迁移)。迁移登记一个默认磁盘实例。为所有副本配置指向同一持久目录的绝对路径 `File__DiskRoot`，授予进程读写权限。已有内容时保持该目录与实例的对应关系，切换目录不会迁移数据。ASP.NET Core 表单缓冲超出内存阈值会使用临时磁盘，需为 `ASPNETCORE_TEMP` 或系统临时目录预留空间。

`File__AllowAnonymousUpload` 默认关闭，仅环境名为 `Testing` 或 `Development` 时可显式启用，重启生效。此开关只放行普通上传，不创建用户身份。当前宿主未接入正式网关身份校验，未登录且未启用联调时返回 401。联调仅绑定隔离网络或本机回环地址。

在 aspnet-core 目录设置好测试库连接串和 `File__DiskRoot` 后启动。另开终端，用本地文件执行第二条命令。

```sh
DOTNET_ENVIRONMENT=Testing File__AllowAnonymousUpload=true dotnet run --project services/src/Nexus.File.HttpApi.Host -- --urls http://127.0.0.1:5086
curl --fail-with-body -F 'file=@./README.md' http://127.0.0.1:5086/api/file/files
```

成功返回文件 ID、V1 和待归档状态。默认实例不可写时返回 503 和 `Nexus.File:DefaultStorageUnavailable`。已完成的归档登记由后续工单接入 Worker 执行器。详见[传输设计](../../../../docs/file/upload/design.md)。
