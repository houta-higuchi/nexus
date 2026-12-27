# Nexus.File.Domain

[领域模块](NexusFileDomainModule.cs)维护文件、版本与存储规则，定义仓储和存储接口。依赖共享层，业务时间使用 UTC。

[标签识别定义](Recognition/Entities/TagRecognitionProfile.cs)与[语义及限制](Recognition/ValueObjects/TagRecognitionDefinition.cs)保持一级标签绑定和独立修订。未配置时没有记录。定义不改变现有上传或归档行为。

[归档预演](Archives/DomainServices/ArchiveSimulationManager.cs)在获准合成样本中复用归档匹配，返回目录与来源差异。当前仅供隔离验证，未注册读取器或正式执行入口。详见[范围及限制](../../../../../docs/file/recognition/changes/0008-archive-simulation.md)。

[方案草稿](Recognition/Entities/SchemeDraft.cs)维持可编辑修订。[文件名方案](Recognition/ValueObjects/FilenameScheme.cs)按规则顺序预览获准文件名，核对当前标签定义与条件，返回字段及原因，不绑定正式值。

[试运行](Recognition/Entities/SchemeTrial.cs)保存独立的合成候选、指标和所用[快照](Recognition/ValueObjects/SchemeSnapshot.cs)。[版本](Recognition/Entities/SchemeVersion.cs)固定草稿与各目标的定义修订和规则。草稿编辑不改变已发布版本，停用及回退只更新当前选择及其修订。
