# IAM API 接入 Nacos

先按[统一登录部署说明](../../iam/login/deployment.md)准备数据库、认证中心和 IAM API。仅向 [IAM API 宿主](../../../aspnet-core/services/src/Nexus.Iam.HttpApi.Host/README.md)注入本页参数。其他服务保持原有配置。接入代码见 [Framework 组件](../../../aspnet-core/framework/src/Nexus.Configuration.Nacos/README.md)。

## 发布一份服务文档

以 Nacos 3.2.4 为例，启用鉴权，使用受信任的 HTTPS 地址。每个环境使用独立的 Namespace ID，按实际 ID 精确匹配。Group 示例为 `NEXUS`，Data ID 由稳定的服务标识组成，例如 `iam-api.json`。同一服务的所有副本使用同一份文档。后续 Python 和服务端 TypeScript 可沿用命名与格式，各服务独立分配身份和文档。

使用独立的发布身份写入 UTF-8 JSON 对象。用嵌套对象表达层级，保留数字和布尔类型。禁止大小写或层级展开后重复的键，禁止包含本地引导节 `Nacos`。

```json
{
  "Audit": {
    "RetentionDays": 7
  }
}
```

上例对应 .NET 键 `Audit:RetentionDays`。双下划线仅用于部署环境变量。IAM API 启动时会执行审计清理，此后每 24 小时再执行一次。**缩短保留期前请先确认数据保留要求，回退配置无法恢复已经清除的记录。**

## 注入到服务进程

复制[无凭据示例](iam-api.env.example)并替换地址与资源标识。由部署密钥服务另行注入 `Nacos__Username` 和 `Nacos__Password`，运行身份仅授予目标资源的读取权限。禁止将凭据放入命令行、镜像、日志或示例文件。

| 变量 | 作用 |
| --- | --- |
| `Nacos__Enabled` | 省略或设为 `false` 时保持原有配置源，不访问 Nacos。 |
| `Nacos__ServerUrl` | 含 `/nacos` 上下文的 HTTPS 地址，仅回环测试允许 HTTP。 |
| `Nacos__NamespaceId`、`Nacos__Group`、`Nacos__DataId` | 三项必须与发布目标一致。 |
| `Nacos__TimeoutSeconds` | 登录与读取共用的总时限，默认 10 秒。 |

迁入 Kubernetes 时，可继续访问原有自建 Nacos。只允许相应服务访问其私网入口，确保 Pod 能验证证书。把上述示例中的普通变量放入专用 ConfigMap，用受限 Secret 或密钥服务注入凭据。下例为 IAM API 容器配置片段。业务 JSON 仅维护在 Nacos 中。

```yaml
envFrom:
  - configMapRef:
      name: iam-api-nacos
env:
  - name: Nacos__Username
    valueFrom:
      secretKeyRef:
        name: iam-api-nacos-reader
        key: username
  - name: Nacos__Password
    valueFrom:
      secretKeyRef:
        name: iam-api-nacos-reader
        key: password
```

浏览器禁止访问 Nacos。禁止把服务端变量映射为 `VITE_*`、静态资源或浏览器运行时配置。网关只向受信任的业务服务转发，不向浏览器返回 Nacos 地址、身份或配置文档，不提供按资源或键名查询、转发或导出配置的接口。

## 生效与回退

应用配置按键合并。优先级从高到低为显式测试覆盖、命令行、环境变量、Nacos、本地应用配置文件、消费者默认值。临时设置 `Audit__RetentionDays=14` 后重启可覆盖远程的 7。撤销该变量并重启后恢复 7。有效文档缺少该键时沿用本地配置，均未设置时使用 90 天。IAM 仍要求保留天数为正整数。

1. 发布后重启服务。先在隔离环境运行下文的宿主测试，核对目标文档为 7 天时保留 6 天前的记录、清除 8 天前的记录。
2. 启用后若引导参数缺失、鉴权失败、超时、文档不存在或无效，启动会失败。按失败阶段、资源标识和错误类别排查。不要输出令牌、凭据或响应正文。运行中的实例使用启动快照，平台断连、发布或回滚都不会刷新该快照。
3. 回滚文档后重启所有副本。若要停用接入，先恢复必要的本地配置，再设置 `Nacos__Enabled=false`、重启并核对审计保留期。检查命令行和环境变量中是否仍有临时覆盖。

## 自动化验证

按[前端说明](../../../apps/README.md)准备 Node 24 和 Corepack，在三个应用各自根目录执行 `corepack pnpm install --frozen-lockfile`。回到仓库根目录执行[验证脚本](verify-browser.mjs)。脚本检查示例变量、前端依赖和环境映射，再使用无害的地址、账号、密码与配置标记串行构建三个应用，扫描各自的 `dist`。请在隔离的构建环境运行，勿使用真实服务凭据。

```sh
node docs/framework/configuration-center/verify-browser.mjs
```

复用上述构建结果时，先确认前端源码和依赖锁文件相同，再加 `--check-dist` 仅复查输入和产物。该选项不会注入标记或重新构建。

按[后端验证说明](../../../aspnet-core/docs/testing.md)准备 .NET 10 和 Docker。在 `aspnet-core/` 下执行下列命令，检查项目与路由边界、宿主实际行为及发布目录中的组件。

```sh
dotnet restore Nexus.slnx
dotnet build Nexus.slnx --no-restore
dotnet test test/Nexus.Architecture.Tests --no-build -m:1
dotnet test modules/iam/test/Nexus.Iam.IntegrationTests --no-build -m:1 --filter 'FullyQualifiedName~IntegrationTests.Architecture|FullyQualifiedName~Nacos'
dotnet publish services/src/Nexus.Iam.HttpApi.Host -c Debug --no-build
test -f services/src/Nexus.Iam.HttpApi.Host/bin/Debug/net10.0/publish/Nexus.Configuration.Nacos.dll
```
