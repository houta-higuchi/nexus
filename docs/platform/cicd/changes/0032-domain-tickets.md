# 0032 拆分 nekopang.site 域名切换工单

## 变更背景

[域名切换规格](../domain-spec.md)已关联[父工单 #17](https://github.com/houta-higuchi/nexus/issues/17)。既有 CI/CD 工单负责实际切换和首次外网验收，需补齐切换前可以独立验证的工作以及后续发布复验。

## 变更内容

按用户确认的八项拆分发布 GitHub 子工单，设置直接依赖、分类标签和 Nexus Project 字段。在[验收矩阵](../tasks.md)关联 T13、用户故事和工单。

## 变更范围

仅限域名切换工单、验收索引与本记录。为 [#279](https://github.com/houta-higuchi/nexus/issues/279) 追加四项直接前置，保留 [#278](https://github.com/houta-higuchi/nexus/issues/278) → #279 → [#280](https://github.com/houta-higuchi/nexus/issues/280) 的原有依赖。

## 不涉及范围

不修改父工单正文、标签或进度，不创建本地工单副本，不改应用、发布流水线、服务器、DNS、证书或授权配置。

## 影响分析

公开工单只描述行为和脱敏验收要求。准备工作可以在隔离环境并行进行，涉及公网的操作仍须满足容量、接入及另行授权条件。

## 最终实施结果

已发布 [#301 至 #308](https://github.com/houta-higuchi/nexus/issues/17)，在[验收矩阵](../tasks.md)关联 23 条用户故事和 27 项验收条件。八张工单均使用 ready-for-agent 标签，加入 Nexus Project 的 Platform 模块、T13 阶段，未排期，状态为 Backlog。

通过 GitHub API 回读比对八张工单的标题、正文、分类、父子关系、直接前置与看板字段。#279 保留 #278，新增 #301、#304、#305 和 #307。#280 仍依赖 #279，#308 直接依赖 #306 和 #280。未执行线上切换或业务验收。
