import type { ModalConfig } from '#/hooks';

export const editUserTitle = '编辑用户';

export const userModalConfig = {
  title: '新增用户',
  confirmText: '保存',
} satisfies ModalConfig;

export const passwordModalConfig = {
  title: '重置密码',
  confirmText: '重置',
} satisfies ModalConfig;

export const roleModalConfig = {
  title: '分配角色',
  confirmText: '保存',
} satisfies ModalConfig;
