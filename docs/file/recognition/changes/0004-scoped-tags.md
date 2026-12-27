# 0004 分类值的业务范围

## 变更背景

[工单 #311](https://github.com/houta-higuchi/nexus/issues/311) 对应 [Q51、Q73](../requirements.md)。原来同一分类下的同码只能表示一个值。两家工厂可能使用相同的条码，不能默认推定工厂。Q64 已确认沿用 File 六层和 PostgreSQL，分类、可空稳定范围 ID 与区分大小写的原值联合判重，旧值保留空范围。

## 变更内容与范围

本次功能变更限于 File 后端、隔离数据库迁移、测试及相关设计说明。验证分类值身份、同码隔离、带范围检索与目录分层的可行边界。旧入口只读写无范围值，保护已有关系、原始大小写和归档结果。

## 不涉及范围

不分配旧值所属工厂，不实现分类或子值合并。不发布新的页面、远程或应用契约、清单、执行器与授权，不启用真实扫码与自动归档新能力，不修改共享数据库或部署环境。

## 影响分析

不增加跨模块依赖。旧版 PostgreSQL 写入冲突目标与新唯一索引不兼容，隔离迁移前需停写并备份，旧节点不得混跑。有范围值时禁止破坏性降级。File Admin 的子值、上传、文件标签、详情与检索、任务及 Worker 和索引来源应保持旧读写边界。按[授权约束](../authorization.md)，应用准入、标签管理及已有四用途均不授予新权限。

## 既有入口与授权影响

下表除内部索引路由外均相对 `/api/file`。现有入口仍受其原有应用、主体、操作和资源检查约束。未增加对外字段、网关路由、任务类型或授予范围的权限。

| 主体与用途 | 接口或任务 | 兼容边界 |
| --- | --- | --- |
| File Admin 用户维护标签 | GET、POST /tags/{id}/values，PATCH、DELETE /tags/{id}/values/{valueId}，POST /tags/{id}/merge/{targetId} | 空范围内计数、创建、启停及删除，合并限普通标签 |
| 上传调用者及 File Admin 用户 | POST /files、/uploads、/uploads/{uploadId}/complete、/files/{fileId}/copy，PATCH /uploads/{uploadId}/metadata，PUT /files/{fileId}/tags | 仅解析空范围，原接口不接收范围 ID。全量编辑保留不可见关联 |
| File Admin 用户读文件 | GET /files、/files/{fileId}、/files/{fileId}/history、/files/operations | 扫码、过滤、详情及标签历史排除范围值 |
| 用户发起与 File Worker 执行 | POST /tasks/batch，POST /archive-rules，PUT /archive-rules/{id}，批量标签、单文件归档、规则重算及合并 | 按旧可见关联处理，不写范围目录、不移除范围关联 |
| 已有索引执行方 | POST /internal/file/index-scopes/{scopeId}/members | 不从范围关联投影标签。索引订阅范围不能代替业务范围 |

## 验证边界

- Unit Test 由公开领域操作验证判重和合并限制，不证明数据库约束。
- Integration Test 以隔离 PostgreSQL 迁移、公开领域及既有应用入口验证兼容，受控合成数据不能证明真实角色授权。
- Static Analysis 和 Build Verification 核对架构、文档和构建。对外授权与契约待评审，当前不能将网关、服务直调及浏览器的新操作标为已验收。

## 最终实施结果

已接入分类值身份和[隔离迁移](../../../../aspnet-core/modules/file/src/Nexus.File.EntityFrameworkCore/Migrations/20261227102447_ScopedTagValues.cs)。沿用 C 排序规则，唯一索引使用 NULLS NOT DISTINCT。空范围与指定范围分开，拒绝全零范围。迁移不分配范围，不改变旧 ID、启停状态或关联。回退须停写、备份并核对范围数据，存在有范围值时停止降级，必要时恢复同一时点的配套备份。

| 场景 | 实现与限制 |
| --- | --- |
| FR03.1 | TagManager 在分类锁内按范围创建、启停。ITagRepository.ScanAsync 只消费当前分类已获准的范围与文件配对，精确匹配后按范围和文件 ID 排序。省略范围时保留分组标识，总数为获准的范围与文件组合数，不返回默认选择。合成配对仅供验证，真实上游许可及作用域来源待评审 |
| FR03.2 | ArchiveMatch.ForScope 接收同一根目录的完整范围映射，按范围名、原值两层规划。名称重复或范围缺失返回 ScopeConflict，不生成路径。旧归档执行器不接收这类计划。部署前仍需评审专用根、完整映射来源、已有目录冲突与持久化规则 |
| FR03.3 | 分类值身份含分类、范围和区分大小写的原值。合并占用、关联转移均限普通标签 |
| FR03.4 | 已在本工单工作树构建 File 集成测试工程及引用的六层、迁移、API 与 Worker 工程，0 警告、0 错误。工单证据回填和集成分支验收另计 |

### 本地自动化证据

从 `aspnet-core/` 运行，设置 `DOTNET_PROCESSOR_COUNT=2`，取消 `Audit__RetentionDays` 和 `NEXUS_FILE_TEST_S3`。

| 类型 | 命令或检查 | 结果 |
| --- | --- | --- |
| Build Verification | `dotnet build modules/file/test/Nexus.File.IntegrationTests --no-restore -m:1` | 通过 |
| Unit Test | `dotnet test modules/file/test/Nexus.File.Domain.Tests -m:1` | 23 项通过，含分类值身份、范围层冲突和禁止分类合并 |
| Unit Test | `dotnet test modules/file/test/Nexus.File.Application.Tests -m:1` | 8 项通过，含模块装配和映射 |
| Static Analysis | `dotnet test modules/file/test/Nexus.File.EntityFrameworkCore.Tests -m:1` | 1 项通过，设计时 PostgreSQL 模型与迁移快照一致 |
| Integration Test | [范围标签](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Tags/ScopedTagTests.cs)和[迁移](../../../../aspnet-core/modules/file/test/Nexus.File.IntegrationTests/Tags/ScopedTagMigrationTests.cs) | 7 项通过。旧标签 5 项、搜索 3 项、归档 8 项、批量合并 9 项和空库迁移 1 项也通过，共 33 项，无跳过 |
| Static Analysis | 变更文档相对链接、目录结构和 Git 空白检查 | 119 个本地链接可达，目录和空白检查通过 |

复现上述集成测试可执行以下命令。

```sh
dotnet test modules/file/test/Nexus.File.IntegrationTests --no-build -m:1 \
  --filter 'FullyQualifiedName~ScopedTag|FullyQualifiedName~Tags.TagTests|FullyQualifiedName~SearchTests|FullyQualifiedName~Archives.ArchiveTests|FullyQualifiedName~MergeBatchTests|FullyQualifiedName~Bootstrap.MigrationTests'
```

补充全量编辑后的回查断言后，用标准测试工程单独复跑 `Legacy_lists_scan_history_and_full_edits` 通过。已确认旧入口提交空集合后，按获准的范围和文件配对仍可精确命中原关联。该用例计入上述 33 项，不重复计数。

数据库用例使用原测试夹具按用例启动 `postgres:16-alpine`。旧版 HTTP 拒绝未知的 scopeId 字段时返回 400，测试直接检查状态码与拒绝后的记录数。直接调用应用服务时，使用同一测试身份移除 File 访问资格，模拟撤回。识别范围授权、网关与真实角色均未由模拟身份验证。

### 限制

文件操作历史按当前 TagValues 的 ScopeId 排除有范围的标签增删记录。现有服务禁止删除有范围的值。以后若物理清理这些值，历史查询会失去范围依据，可能重新显示相关标识。开放清理前应先为历史记录保留可独立判断的范围依据，并验证删除后继续隔离。

新能力保持关闭。File Admin 的管理员和操作员尚不能通过页面、网关或服务直调提交业务范围。范围授权来源、管理和扫码契约、目录规则写入、网关与服务撤权及审计联调仍待完成，未验证真实工厂或生产数据。
