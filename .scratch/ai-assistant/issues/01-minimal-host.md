Status: ready-for-agent
Blocked by: None

# 01: Node.js 最小宿主

**What to build**

合成请求穿过契约和实现，非法依赖无法构建。

Phase 0 · 规格用户故事 79 · 验收 T01

**不涉及范围**　正式业务模块、真实模型和企业身份接入。

## 验收条件

- [ ] Build Verification · 锁定 Node.js、pnpm、TypeScript、NestJS、Fastify 和 Pi 版本，按工作区说明从干净安装分别构建契约、实现和最小宿主。
- [ ] Build Verification · 启动宿主，发起合成查询并得到契约声明的结果，替换装配实现后调用方无需修改。
- [ ] Static Analysis · 用 dependency-cruiser 和清单检查验证合法依赖通过，跨包深层导入、反向依赖、循环及契约泄漏 Pi 类型的样本分别失败。

## 实施约束

实施前登记变更，遵守仓库的模块边界和验证规范。仅用隔离合成资料。记录环境版本、复现输入、实际观测、失败条件及推荐路径。原型结果不能替代生产验收。

## Comments
