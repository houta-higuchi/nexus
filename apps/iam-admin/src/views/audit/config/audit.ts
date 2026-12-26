import type { FormConfig } from '#/hooks';

export const search: FormConfig = {
  layout: 'inline',
  showCollapseButton: false,
  submitOnEnter: true,
  schema: [{
    fieldName: 'id', label: '关联请求 ID 或决策标识', component: 'Input', defaultValue: '',
    componentProps: { allowClear: true, maxlength: 64, placeholder: '关联请求 ID 或决策标识' },
  }],
};

export const columns = [
  { dataIndex: 'time', title: '时间' },
  { dataIndex: 'actor', title: '操作者 / 原始主体' },
  { dataIndex: 'target', title: '对象' },
  { dataIndex: 'application', title: '应用' },
  { dataIndex: 'action', title: '事件' },
  { dataIndex: 'result', title: '结果' },
  { dataIndex: 'after', title: '变更后 / 委派链', width: 400 },
  { dataIndex: 'before', title: '变更前', width: 260 },
  { dataIndex: 'ip', title: 'IP' },
  { dataIndex: 'device', title: '设备' },
  { dataIndex: 'requestId', title: '关联请求 ID' },
];

export const reasons: Record<string, string> = {
  Caller: '调用方身份不匹配', Field: '字段许可不符合要求', Inactive: '用户不可用',
  MandatoryPolicy: '强制策略无法执行', Resource: '资源不符合委派要求',
  ServiceGrant: '服务授权不足', SourceFeature: '上游功能授权不足',
  TargetEntry: '目标入口不允许委派', TargetUse: '目标用途不匹配', UserScope: '用户数据范围不足',
};
