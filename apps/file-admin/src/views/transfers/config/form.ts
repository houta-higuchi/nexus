import type { FormConfig, FormSchema, ModalConfig } from '#/hooks';

const mode = {
  fieldName: 'mode', component: 'RadioGroup', label: '上传方式', defaultValue: 'parts',
  componentProps: {
    options: [{ label: '分片续传', value: 'parts' }, { label: '普通上传', value: 'form' }],
  },
} satisfies FormSchema;

const tags = {
  fieldName: 'tags', component: 'Textarea', label: '统一标签', defaultValue: '',
  componentProps: { rows: 3, placeholder: '每行一个，例如生产文件或条码:123' },
} satisfies FormSchema;

export const uploadForm = { schema: [mode, tags] } satisfies FormConfig;
export const versionForm = {
  schema: [mode, {
    fieldName: 'description', component: 'Input', label: '版本说明', defaultValue: '',
    componentProps: { placeholder: '本次版本说明' },
  }],
} satisfies FormConfig;

export const correctionForm = {
  schema: [{
    fieldName: 'path', component: 'Input', label: '目标目录', defaultValue: '',
    componentProps: { placeholder: '绝对虚拟路径，留空清除目录' },
  }, { ...tags, label: '文件标签' }],
} satisfies FormConfig;

export const uploadModal = {
  title: '上传文件', confirmText: '开始上传', fullscreenButton: false,
} satisfies ModalConfig;

export const versionModal = {
  title: '确认基础版本', confirmText: '确认并重试', fullscreenButton: false,
} satisfies ModalConfig;

export const correctionModal = {
  title: '修正元数据', confirmText: '修正并重试', fullscreenButton: false,
} satisfies ModalConfig;
