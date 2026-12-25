// 异步进度与失败明细只传错误码。同步请求沿用服务端本地化消息。
const reasons: Record<string, string> = {
  InvalidSegment: '标签值无法生成有效目录名',
  MultipleCategories: '多个分类同时存在多个值',
  'Nexus.File:BatchFailures': '部分文件处理失败，请查看失败明细。',
  'Nexus.File:DefaultStorageUnavailable': '默认存储暂时不可写。',
  'Nexus.File:DirectoryCycle': '不能将目录移到自身或其子目录下。',
  'Nexus.File:DirectoryDeleting': '目录正在删除，暂时无法使用。',
  'Nexus.File:DirectoryMaintained': '该目录仍由归档规则维护。',
  'Nexus.File:DirectoryMissing': '目录已不存在。',
  'Nexus.File:DirectoryNotEmpty': '目录非空，请确认删除范围。',
  'Nexus.File:DuplicateDirectoryName': '同一目录下已有该名称。',
  'Nexus.File:DuplicateTag': '标签名称已存在。',
  'Nexus.File:FileMissing': '文件或版本已不存在。',
  'Nexus.File:InvalidDirectoryName': '目录名称无效。',
  'Nexus.File:InvalidFileFilter': '请检查文件筛选条件。',
  'Nexus.File:InvalidRule': '请检查规则名称、根目录、标签和修订号。',
  'Nexus.File:InvalidStorage': '请检查存储名称、位置和凭据。',
  'Nexus.File:InvalidTag': '请检查标签名称和子标签值。',
  'Nexus.File:InvalidTask': '请检查任务操作及其参数。',
  'Nexus.File:InvalidUpload': '上传参数或文件内容无效。',
  'Nexus.File:ManualSourceRequired': '需要先建立手动关联。',
  'Nexus.File:RuleMissing': '归档规则不存在。',
  'Nexus.File:RuleRevisionConflict': '归档规则已变更，请刷新后重试。',
  'Nexus.File:SessionUnavailable': '暂时无法验证登录会话。',
  'Nexus.File:StorageConflict': '存储配置冲突或实例仍在使用。',
  'Nexus.File:StorageMissing': '存储实例不存在。',
  'Nexus.File:TagDisabled': '标签或子标签已停用。',
  'Nexus.File:TagInUse': '标签仍在使用或合并中。',
  'Nexus.File:TagMergeConflict': '标签合并存在冲突，请检查关联规则。',
  'Nexus.File:TagMissing': '标签或子标签不存在。',
  'Nexus.File:TagRevisionConflict': '文件标签已变更，请刷新后重试。',
  'Nexus.File:TaskMissing': '任务不存在。',
  'Nexus.File:TaskStateConflict': '任务状态已变化，请刷新后重试。',
  'Nexus.File:UploadConflict': '上传状态或内容冲突，请核对进度。',
  'Nexus.File:UploadMissing': '上传会话不存在或已过期。',
  'Nexus.File:UploadUnavailable': '存储或上传服务暂时不可用，请稍后重试。',
  'Nexus.File:VersionConflict': '基础版本已变更，请确认最新版本后重试。',
};

export function fileFailure(code?: string) {
  if (!code) return '';
  return reasons[code] ?? '处理失败，请稍后重试。';
}
