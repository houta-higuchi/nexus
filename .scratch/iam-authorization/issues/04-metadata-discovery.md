Status: ready-for-agent
Blocked by: 01

# 04: 自动发现与跨语言发布

**What to build**

模块开发者从 .NET 声明自动生成清单，其他语言接入者直接提交同义 JSON。两种方式在 IAM 中产生相同的可授权能力。

阶段 P1 · 规格用户故事 1、2、3、43 · 验收 T01、T02、T21

**不涉及范围**　不交付非 .NET SDK，不修改原隔离示例的运行依赖。

## 验收条件

- [x] Static Analysis · T01　对照真实端点与资源声明，检查稳定编码、参数类型、用途和字段上限。漏登记受控入口、未分类实体或缺少映射时检查失败。
- [x] Integration Test · T02　对等价的 .NET 自动发现结果与外部 JSON 分别发布，查询得到一致的功能、API、逻辑资源及约束。
- [x] Integration Test · T02　启动重放与部署发布遵循同一幂等规则，运行身份没有发布资格时不能修改目录。
- [x] Build Verification · T21　受影响工程构建通过。按仓库约定运行对应自动化测试，涉及前端时同步通过类型检查。

## 实施约束

实施前登记变更，重要架构调整先评审。跨模块仅用公开契约。同步更新受影响文档及验证记录。

## Comments

- 已登记[自动发现与跨语言发布](../../../docs/iam/authorization/changes/0104-metadata-discovery.md)，依照已批准的端点、实体映射及发布协议验收。
- 2026-12-25 [验证结果](../../../docs/iam/authorization/changes/0104-metadata-discovery.md#验证结果)已回填。21 项发现检查覆盖实际 MVC 与 Minimal API、EF 映射、用途、字段上限、继承链和无效声明。两个隔离应用独立发布的目录一致，.NET 启动与外部 JSON 重放均保持 r1，普通令牌修改收到 401。
- 解决方案构建 0 警告 0 错误，通用架构 158 项、Framework 59 项、原独立商品示例 15 项、IAM 发现与发布及装配 30 项通过。同步 66eeae6 后 IAM 集成工程构建及专项复验 27 项通过，均未跳过。
