import type { TableColumnsType } from 'ant-design-vue';
import type { Grant } from '#/api/file/version-grants';
import type { FormConfig, ModalConfig } from '#/hooks';
import { uuid } from '#/api/file/version-grants';

export const purposes: Record<Grant['purpose'], string> = {
  preview: '在线预览', download: '原件下载', qa: 'AI 问答', index: 'AI 索引',
};

export const principalLabels: Record<string, string> = {
  user: '用户', index: '索引机器', online: '在线服务', worker: '任务服务',
};

export const columns = [
  { title: '范围与主体', key: 'source', width: 120 },
  { title: '角色 UUID', dataIndex: 'roleId' },
  { title: '授权组织', dataIndex: 'organizationId', customRender: ({ record }) => record.organizationId ?? '全局' },
  { title: '用途', dataIndex: 'purpose', width: 120, customRender: ({ record }) => purposes[record.purpose] },
  { title: '操作', key: 'actions', width: 120 },
] satisfies TableColumnsType<Grant>;

export const search = {
  layout: 'inline', showCollapseButton: false, showDefaultActions: true, submitOnEnter: true,
  commonConfig: { labelWidth: 48 },
  submitButtonOptions: { content: '查询许可' },
  schema: [
    { fieldName: 'fileId', label: '文件', component: 'Input', rules: uuid,
      componentProps: { placeholder: '文件 UUID', style: { width: '328px' } } },
    { fieldName: 'versionId', label: '版本', component: 'Input', rules: uuid,
      componentProps: { placeholder: '版本 UUID', style: { width: '328px' } } },
  ],
} satisfies FormConfig;

export const grantForm = {
  layout: 'vertical',
  schema: [
    { fieldName: 'roleId', label: 'IAM 角色', component: 'Input', rules: uuid,
      componentProps: { placeholder: '角色 UUID' } },
    { fieldName: 'scope', label: '分配范围', component: 'RadioGroup', defaultValue: 'organization',
      rules: 'selectRequired', componentProps: { options: [
        { value: 'organization', label: '指定组织' }, { value: 'global', label: '全局' },
      ] } },
    { fieldName: 'organizationId', label: '授权组织', component: 'Input', rules: uuid,
      componentProps: { placeholder: '授权组织 UUID' },
      dependencies: { triggerFields: ['scope'], if: values => values.scope === 'organization' } },
    { fieldName: 'purpose', label: '许可用途', component: 'RadioGroup', rules: 'selectRequired',
      componentProps: { options: Object.entries(purposes).map(([value, label]) => ({ value, label })) } },
  ],
} satisfies FormConfig;

export const grantModal = {
  title: '授予指定版本许可', confirmText: '确认授予', class: 'w-[540px]',
} satisfies ModalConfig;

export const revokeModal = {
  title: '撤回指定版本许可', confirmText: '确认撤回',
} satisfies ModalConfig;

export const inspector = {
  layout: 'inline', showCollapseButton: false, showDefaultActions: true,
  submitButtonOptions: { content: '查询余权' },
  schema: [
    { fieldName: 'userId', label: '用户', component: 'Input', rules: uuid,
      componentProps: { placeholder: '用户 UUID', style: { width: '328px' } } },
    { fieldName: 'purpose', label: '用途', component: 'RadioGroup', defaultValue: 'qa', rules: 'selectRequired',
      componentProps: { options: Object.entries(purposes).filter(([value]) => value !== 'index')
        .map(([value, label]) => ({ value, label })) } },
  ],
} satisfies FormConfig;
