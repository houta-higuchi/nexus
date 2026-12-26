Status: ready-for-agent
Blocked by: 10

# 15: TXT 与 Markdown 受控阅读

**What to build**

用户从 TXT 或 Markdown 回答打开指定版本的获准行范围。File 复核预览并交付局部内容，助手按原始行号及标题定位。

指定文件问答 · 增量规格用户故事 25、29、31 · 验收 T13、T15、R1

**责任模块**　File、AI、Knowledge、助手前端

**原工单关联**　衔接 AI 20、22、31，补齐真实文本同版打开和独立预览授权。

**不涉及范围**　不以完整原件、下载链接或无授权的原文缓存代替预览。

## 验收条件

- [ ] Unit Test · 对照换行、空行、标题和代码块，核对行号与来源位置，定位不可靠时不虚构精度。
- [ ] Integration Test · 用户经真实 SSO 提问并点击引用，验证 TXT 原始行与 Markdown 标题及行范围。途中发布新版后仍打开有权的原版。
- [ ] Integration Test · 核对网关和服务直调，只交付获准范围。篡改版本或越界请求不能取得未授权内容，缺少局部预览能力时不退回整份文件。
- [ ] Integration Test · 单独撤销预览后重新打开被拒，获准的事实和定位仍可查看，下载资格不因预览成功而产生。

## 实施约束

实施前登记变更，跨模块仅依赖经评审的公开契约。同步受影响文档，执行相关工程的 Static Analysis 和 Build Verification。真实联调用隔离资料。必要服务或契约缺失时保留 BLOCKED，不用合成结果放行。

## Comments
