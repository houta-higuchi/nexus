import type { FormConfig, FormSchema } from '#/hooks';
import type { VxeTableGridColumns } from '#/adapter/vxe-table';
import type { Machine } from '#/api/machines';
import type { Organization } from '#/api/organization';

export const columns = [
  { field: 'name', title: '机器名称', minWidth: 130 },
  { field: 'kind', title: '主体种类', slots: { default: 'kind' }, minWidth: 110 },
  { field: 'clientId', title: '客户端编号', minWidth: 130 },
  { field: 'application', title: '所属应用', minWidth: 100 },
  { field: 'organizationId', title: '工厂组织 ID', minWidth: 170, showOverflow: 'tooltip' },
  { field: 'enabled', title: '状态', slots: { default: 'status' }, width: 95 },
  { title: '操作', slots: { default: 'actions' }, width: 130 },
] satisfies VxeTableGridColumns<Machine>;

export function machineForm(
  editing: boolean,
  options: { label: string; value: string }[],
  factories?: Organization[],
): FormConfig {
  const createFields: FormSchema[] = editing ? [] : [
    { fieldName: 'name', label: '机器名称', component: 'Input', rules: 'required',
      componentProps: { placeholder: '机器名称', maxlength: 100 } },
    { fieldName: 'clientId', label: '客户端编号', component: 'Input', rules: 'required',
      componentProps: { placeholder: '客户端编号', maxlength: 100 } },
    { fieldName: 'application', label: '所属应用', component: 'Input', rules: 'required',
      componentProps: { placeholder: '客户端所属应用编码', maxlength: 64 } },
  ];
  if (!editing && factories) {
    createFields.push({
      component: 'Select', fieldName: 'organizationId', label: '所属工厂', rules: 'selectRequired',
      componentProps: {
        options: factories.filter(node => node.kind === '工厂' && node.enabled)
          .map(node => ({ label: node.name, value: node.id })),
        optionFilterProp: 'label', showSearch: true, placeholder: '选择启用的工厂，登记后不可更改',
      },
    });
  }
  return {
    layout: 'vertical',
    schema: [
      ...createFields,
      { fieldName: 'roleIds', label: '适用角色', component: 'CheckboxGroup', defaultValue: [], componentProps: { options } },
      { fieldName: 'enabled', label: '启用身份', component: 'Switch', defaultValue: true },
    ],
  };
}
