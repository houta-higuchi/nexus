# PostgreSQL 命令监测

随 [Nexus.Observability](../README.md) 启用。只订阅 Npgsql 10 的命令活动，覆盖 EF Core 查询、`ExecuteUpdate`、直接使用驱动的参数化或原生 SQL。数据库操作以实际驱动执行次数为准。多行更新计一次，拆分查询、重试按实际命令分别计数。无需在 EF Core 再注册拦截器。

- `Tracing:PostgreSql` 默认启用。每条采样命令保留原客户端 Span、父操作及耗时，名称和 `db.operation.name` 为 SELECT、UPDATE、INSERT、DELETE、MERGE、CALL 或 OTHER。逻辑库 `db.namespace` 限 63 个 ASCII 字母、数字、下划线或连字符。
- 指标只受 `Metrics:Enabled` 控制。计数 `nexus.postgresql.commands` 和秒直方图 `db.client.operation.duration` 来自全部命令。按 `db.operation.name`、`nexus.db.result`（success、failure）及失败时的 `nexus.db.error` 分组。错误类别依据驱动提供的 SQLSTATE 或异常类型判定，无法识别时使用 other。统计超过 1 秒的次数时用总数减去 1 秒以内的累计数。
- [模板规则](PostgreSqlQuery.cs)仅接受受限单语句，最多 4096 个字符。将参数统一为 `?`，标识符显示为 `#`。指纹保留表、列差异，忽略参数名、参数值及空白差异。含字面量、注释、多语句分隔符或其他不支持词法的 SQL 省略模板及指纹。仅在追踪中按 `db.query.text` 和 `db.query.fingerprint` 归类。采样后的同类样本数不可直接折算为全量频率。
