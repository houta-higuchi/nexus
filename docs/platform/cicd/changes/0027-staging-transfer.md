# 0027 缩短托管制品传输时间

## 变更背景

[PR #2](https://github.com/houta-higuchi/nexus/pull/2)合并后的[发布](https://github.com/houta-higuchi/nexus/actions/runs/51954347292)已通过 staging 身份、652 项验证和九项打包。两次从 GitHub 运行器向 B 直传，均不足以在接收时限内送完约 318 MB。B 可从相同 GitHub 制品的临时地址读取分段。

## 变更内容与变更范围

在既有受限 SSH 发布协议中增加 GitHub Actions 制品分段获取方式。仍使用 staging 身份、同一轮验证制品和现有验签密钥。运行器核对制品和提交，向 B 传递只读的[临时下载地址](https://docs.github.com/en/rest/actions/artifacts#download-an-artifact)和签名。B 只接受签名绑定的 HTTPS 地址、指定存储域和完整长度。拒绝重定向，核对各段与整包后才导入。保留原流式接收。

## 不涉及范围

不放开 SSH 身份和端口，不将 GitHub 令牌传给服务器，不新建外部存储或付费资源，不更改应用、数据库和 main。不替换正在提供服务的旧版本，直至全部校验通过。

## 影响分析

下载期间在 B 使用限量并发和额外暂存空间，退出后清除临时文件。短期链接不写入日志、参数或配置。传输失败保持旧应用，允许用同一次运行的制品重试部署作业。限制仍为单次只接收一个发布，服务器未通过检查时停止。

## 最终实施结果

待验证。
