# 0096 指定文件问答集成补齐工程登记

## 变更背景

[指定文件问答](../../../../.scratch/ai-file-qa/spec.md)新增 Node.js 源文件、测试及契约检查脚本。部分入口未纳入[全仓部署计划](../../../../deploy/README.md)，集成分支无法生成本地计划。

## 变更内容与范围

功能集成修正。沿用 [0057](0057-inventory.md) 的分类，仅在[工程登记](../../../../deploy/inventory/projects.py)逐项补齐集成至 `ad96c3fc` 的本次新增入口。Node.js 源文件归开发，测试、夹具和检查脚本归验证。

## 不涉及范围

不改发现规则、增量分析、服务与节点配置、发布范围、业务实现、契约或 ADR。不访问主机，不构建制品或执行部署。

## 影响分析

无新增依赖，不新增页面、路由、内部调用、业务任务或授权。新增登记不绑定服务。修改登记表本身仍按现有基础配置规则分析。通过既有 `./deploy/nexus plan` 核对漏登、用途和服务归属，运行部署工具回归。验证只覆盖本地工程盘点，不证明文件问答通过业务验收。

## 最终实施结果

`./deploy/nexus plan` 首次退出 1，报告 48 个未登记入口。逐项核对 `c1aaacbc..ad96c3fc` 的新增文件后，登记 19 个开发入口及 29 个验证入口。

- Build Verification 通过 `python3 -m compileall -q deploy` 与 `./deploy/nexus plan`。核对计划 JSON 中 48 项的用途，服务列表均为空。计划共 491 项登记，保留 3 个静态站点、5 种常驻业务镜像、1 种迁移任务和 19 项执行顺序。
- Unit Test 与 Integration Test 运行 `python3 -m unittest discover -s deploy/tests -v`，62 项通过，零跳过。
- Static Analysis 通过 `sh -n deploy/nexus`、`uvx --offline mypy deploy`（25 个源文件）、本记录目录和本地链接检查。
