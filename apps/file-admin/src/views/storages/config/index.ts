import type { Storage, StorageStatus } from '#/api/file/storage';
import type { Column } from '#/hooks/file-grid';
import type { FormConfig, ModalConfig } from '#/hooks';

export const states: Record<StorageStatus, string> = {
  Enabled: '可读写', Draining: '排空中', ReadOnly: '只读', Disabled: '已停用',
};
export const colors: Record<StorageStatus, string> = {
  Enabled: 'success', Draining: 'warning', ReadOnly: 'processing', Disabled: 'default',
};
export const transitions: { to: StorageStatus; title: string; hint: string }[] = [
  { to: 'Draining', title: '开始排空', hint: '停止新建会话，已有会话可继续写入。' },
  { to: 'ReadOnly', title: '转为只读', hint: '仍有活跃会话或写入时，需等待排空后再试。' },
  { to: 'Disabled', title: '紧急停用', hint: '将立即禁止后续读写，包括历史文件下载。' },
  { to: 'Enabled', title: '恢复读写', hint: '恢复该实例的读写能力。' },
];
export function available(status: StorageStatus) {
  return transitions.filter(({ to }) =>
    to === 'Draining' ? status === 'Enabled' : to === 'ReadOnly' ? status === 'Draining' : to !== status);
}
export const columns: Column<Storage>[] = [
  { title: '实例名称', minWidth: 175, slots: { default: 'name' } },
  { field: 'provider', title: '类型', width: 96 },
  { field: 'location', title: '位置别名', minWidth: 126 },
  { title: '状态', width: 104, slots: { default: 'status' } },
  { title: '操作', minWidth: 464, slots: { default: 'actions' } },
];
export const storageModal = { title: '新增存储', confirmText: '保存', fullscreenButton: false } satisfies ModalConfig;
export function storageForm(editing: boolean): FormConfig {
  return { schema: [
    { fieldName: 'name', component: 'Input', label: '实例名称', rules: 'required', componentProps: { maxlength: 100 } },
    { fieldName: 'provider', component: 'RadioGroup', label: '存储类型', defaultValue: 'Disk',
      componentProps: { disabled: editing, options: [{ label: '磁盘', value: 'Disk' }, { label: 'S3', value: 'S3' }] } },
    { fieldName: 'location', component: 'Input', label: '位置别名', rules: 'required',
      componentProps: { disabled: editing, maxlength: 64, placeholder: 'API 与 Worker 预配置的别名' } },
    { fieldName: 'accessKey', component: 'InputPassword', label: '访问密钥', defaultValue: '',
      componentProps: { autocomplete: 'new-password', maxlength: 512, placeholder: editing ? '留空保留原凭据' : 'Access Key' },
      dependencies: { triggerFields: ['provider'], if: v => v.provider === 'S3' } },
    { fieldName: 'secretKey', component: 'InputPassword', label: '私密密钥', defaultValue: '',
      componentProps: { autocomplete: 'new-password', maxlength: 512, placeholder: editing ? '留空保留原凭据' : 'Secret Key' },
      dependencies: { triggerFields: ['provider'], if: v => v.provider === 'S3' } },
  ] };
}
