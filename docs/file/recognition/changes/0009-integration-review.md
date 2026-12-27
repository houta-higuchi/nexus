# 0009 隔离集成复核

## 变更背景

[#300](https://github.com/houta-higuchi/nexus/issues/300) 在本地 587ee4bb 汇合历史来源、范围值、识别定义、草稿、版本及归档预演。组合评审发现旧合并冲突可能被保护检查遮蔽，空样本、目标变更、等待时材料过期和混合拒绝原因需要补验。

## 变更内容与范围

File 功能修正。保留原冲突清单并在预约前检查来源保护，过滤已删除文件后没有可用样本时拒绝预演和复核，按操作核准相关目标、复核材料期限并保留全部拒绝原因。整理目标资格、定义校验、查询、本地输入和安全投影的职责，更新现行组织契约、识别说明和测试。

## 不涉及范围

不改变持久化模型和迁移，不修改其他模块、已批准决策、真实授权或生产数据，不开放新增入口，不推送或部署。

## 影响分析

既有用户合并入口 POST /api/file/tags/{id}/merge/{targetId} 仅调整拒绝优先级。试运行与版本、归档预演仍限本地，按主体、操作、字段、对应目标与范围核验。没有新增依赖、路由、权限清单、发布、网关或执行器配置。仅隔离宿主提供模拟许可。

## 验证边界

已确认公开领域行为用于测试输入与结果，隔离 File 宿主与 PostgreSQL 核验 HTTP 兼容、授权、并发、持久化和审计。按受影响工程执行构建、静态检查及专项回归，隔离验证不能证明真实授权接入。

## 最终实施结果

### 复现与修正

| 工单 | 首次失败 | 修正后专项验证 |
| --- | --- | --- |
| [#310](https://github.com/houta-higuchi/nexus/issues/310) | 迁移后源标签已有保护，同时命中停用规则冲突时返回 TagInUse | 先返回 TagMergeConflict 及对应规则 ID 和停用状态。无规则冲突时仍在预约前检查保护 |
| [#354](https://github.com/houta-higuchi/nexus/issues/354) | 空清单得到零命中的预演结果 | 过滤删除文件后为空时不可预演。无标签的有效文件仍列出缺失标签 |
| [#314](https://github.com/houta-higuchi/nexus/issues/314) | 读取试运行等待目标锁，续发许可使已过期的原材料仍可读取 | 用 PostgreSQL 行锁确认读取已阻塞，推进宿主时钟至原到期点再释放锁，返回 SchemeTrialRequired |
| #314 | 草稿改用 B 后，获准访问已选版本 A 的主体读取 A 仍被拒绝 | 可读取历史 A、当前选择、停用及回退 A。试运行 B 须有 B 许可，发布还须核验原选择 A。只获准 B 时不能读取或停用 A |
| [#313](https://github.com/houta-higuchi/nexus/issues/313) | 单值歧义覆盖格式不符、排除词或反例，三组均只计一次拒绝 | 保留一条 Ambiguous 及其他拒绝原因与位置，三组均零候选、两次拒绝，不回传被拒值 |

合并冲突、空清单和混合拒绝三组红绿试验复用了各自的本机临时日志文件，绿色复测覆盖了最初的失败输出。表中首次结果按当次测试输出记录，未归档原始日志。

### 规范与兼容性

- [目标资格](../../../../aspnet-core/modules/file/src/Nexus.File.Domain/Recognition/ValueObjects/SchemeTarget.cs)和[完整定义修订比对](../../../../aspnet-core/modules/file/src/Nexus.File.Domain/Recognition/ValueObjects/SchemeSnapshot.cs)由领域维护。查询按 ID 升序锁定标签，再批量读取定义。调用权限和范围留在应用层。复用定义的整串校验及排除规则，命中与拒绝判定由 FilenameField 统一处理，保留既有结果编码。
- 本地 RunTrialAsync 改用 RunSchemeTrialInput，预览仍用 PreviewSchemeInput。仅有的测试调用方已同步，字段和校验限制不变。共享受限字段投影、审计捕获与显式试运行审计参数。原来源许可接口移入 Authorization。目录检查要求 Queries 和 Mappings 沿用业务命名空间，已按首次架构检查的结果修正。
- [组织管理契约](../../organization/openapi.yaml)和[设计](../../organization/design.md)说明旧客户端只编辑无范围关联、删除与合并保护、未委派 RemoveTags 单项失败。仅补充说明，未修改路由、字段及许可。

### 自动化验证

在 aspnet-core 目录执行，PostgreSQL 16 使用本机 Docker 的隔离测试容器。

```sh
export DOTNET_PROCESSOR_COUNT=2
unset Audit__RetentionDays NEXUS_FILE_TEST_S3
dotnet restore Nexus.slnx -m:1
dotnet build Nexus.slnx --no-restore -m:1
for suite in Domain Application EntityFrameworkCore; do
  dotnet test "modules/file/test/Nexus.File.$suite.Tests" --no-build -m:1
done
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
file=modules/file/test/Nexus.File.IntegrationTests
dotnet test "$file" --no-build -m:1 --filter 'FullyQualifiedName~Recognition.|FullyQualifiedName~ArchiveSimulationTests|FullyQualifiedName~MergeBatchTests|FullyQualifiedName~ScopedTag'
dotnet build Nexus.slnx --no-restore -m:1 -c Release
for suite in Domain Application EntityFrameworkCore; do
  dotnet test "modules/file/test/Nexus.File.$suite.Tests" --no-build -m:1 -c Release
done
dotnet test test/Nexus.Architecture.Tests --no-build -m:1 -c Release
dotnet test "$file" --no-build -m:1 -c Release --filter 'FullyQualifiedName~Renewed_grant|FullyQualifiedName~Version_access|FullyQualifiedName~Synthetic_trial'
```

- Build Verification · Debug 和 Release 全解构建均零警告、零错误。
- Unit Test · File 领域 49 项、应用 8 项通过。
- Static Analysis · EF 模型一致性 1 项、修正命名空间后架构 183 项通过。13 份 Markdown 的 149 个本地路径、组织管理 OpenAPI 3.0.3 的 YAML 解析及 189 处内部引用、补丁空白检查均通过。
- Integration Test · Debug 组合宿主 52 项全部通过，包括历史来源 10、合并和批量 9、范围标签与迁移 7、定义与迁移 7、草稿 6、版本 8、归档预演 5。

上述共 293 项通过，零跳过。Debug 组合宿主运行期间按架构检查修正了两个命名空间，未改业务逻辑。修正后用 Release 重新构建并复跑领域、应用、EF、架构及版本授权、等待锁时过期、合成试运行 3 项集成测试，均通过。重复运行未累加。

本次仅核验本地隔离边界。真实授权、生产入口和全仓端到端验收仍未执行。
