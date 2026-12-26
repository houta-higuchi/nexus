# 本地全仓部署计划

在受信任的干净检出根目录运行以下命令。只需要 POSIX Shell 和 Python 3.9+ 标准库。

```sh
./deploy/nexus plan
```

成功时标准输出是完整 JSON，失败时向标准错误给出原因并返回非零。只接受 `plan`，不接受额外目标、命令或配置路径。计划读取当前检出的文件，包括未提交的新工程。它不判断 Git 来源是否可信，不读取登录表、环境密钥或 SSH 配置，不安装软件或访问主机。

## 怎样读计划

- `projects` 以仓库相对路径为键。`static` 表示独立站点，`image` 表示常驻业务镜像，`job` 表示按需迁移。`services` 对应节点下同名的服务。两个网关使用同一 WebGateway 镜像，分别挂载 IAM 和 File 静态版本。
- `bundled` 随宿主或站点交付，`build` 仅用于对应站点构建。`test`、`example`、`development` 分别用于验证、示例和开发环境。`infrastructure` 归属监测组件及其维护任务，`tool` 在执行端使用。`planned` 只列待建项目。
- `nodes` 给出上海 Ubuntu 双机的资源、角色、软件和服务。节点的 `volumes` 相对于 `/opt/nexus`，含运维目录。File API 和 Worker 共用 B 的 `data/file`，包含分片。服务 `ports` 仅列宿主机端口，`internal` 不映射，`private` 限私网，`loopback` 仅回环。Nginx 的受控调试端口依次对应 SSO、IAM、File。Certbot 续签等域名阶段再启用。
- `order` 是首次部署的依赖顺序。A 的基础设施和监测先行，B 的 DbMigrator 单执行者依次处理 IAM、File，再启动业务与入口。按需任务的副本数表示执行者数量。六个业务进程各有采集代理，监测故障不作为业务运行时依赖。
- `ready` 是待验证的条件。计划不包含实际安装版本、制品摘要、主机状态或部署成功结论。地址、主机指纹和凭据只显示引用名。

## 新增工程时

1. [入口盘点](projects.py) 独立遍历工程文件。包含 .NET 工程、package.json、前端 main.ts、Node.js 目录中的 TypeScript、Python 项目及脚本、Shell 和 JavaScript 任务、无后缀可执行文件、Compose 和监测配置。部署工具及 scripts、jobs 目录中的无后缀任务也纳入检查。忽略 Git 元数据、依赖、虚拟环境、缓存和构建目录。新类型的入口要同时添加识别规则和拒绝漏登的用例。
2. 按用途更新[工程登记](inventory/projects.py)。.NET 通过仓库内 ProjectReference 反向关联所有使用宿主。支持当前工程的显式相对路径和单层通配符，未运行 MSBuild。前端内部包按各站私有工作区归属。删除或改名时先核对原部署与数据归属。
3. 需要独立运行时，在[服务登记](inventory/services.py)明确服务、角色、卷、必要依赖和就绪判据，并更新[上海样本](environments/shanghai.json)。只填引用名，不填写真实地址或凭据。

## 验证

在仓库根目录执行。测试不依赖 Docker、.NET SDK、前端依赖或云端凭据。

```sh
sh -n deploy/nexus
python3 -m compileall -q deploy
python3 -m unittest discover -s deploy/tests -v
```

可选用 `mypy deploy` 检查标注。参见[变更记录](../docs/platform/cicd/changes/0007-inventory.md)。
