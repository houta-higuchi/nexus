import type { Component, MaybeRef } from 'vue';

import type { ComponentPropsMap, ComponentType } from '#/adapter/component';
import type { VbenFormProps, VbenFormSchema } from '#/adapter/form';

import { isReactive, isRef, unref, watch } from 'vue';

import { useVbenForm } from '#/adapter/form';

// Vben 的兜底分支接受任意字符串，不能用它绕开适配器的属性检查。
type AdapterField = Extract<VbenFormSchema, { component: keyof ComponentPropsMap }>;
type OtherField = Exclude<VbenFormSchema, AdapterField>;

export type FormSchema =
  | AdapterField
  | (Omit<OtherField, 'component'> & {
      component: Component | Extract<ComponentType, `Vben${string}`>;
    });

export type FormConfig = Omit<
  VbenFormProps,
  'handleReset' | 'handleSubmit' | 'schema'
> & { schema: FormSchema[] };

export interface FormEvents<T> {
  onReset?: () => Promise<void> | void;
  onSubmit?: (values: T) => Promise<void> | void;
}

export interface FormApi<T> {
  resetForm(): Promise<void>;
  getValues(): Promise<Partial<T>>;
  validateAndGetValues(): Promise<T | undefined>;
  setValues(values: Partial<T>): Promise<void>;
  updateSchema(patch: (Partial<FormSchema> & { fieldName: string })[]): void;
}

export function useForm<T extends object>(
  config: MaybeRef<FormConfig>,
  events: FormEvents<T> = {},
) {
  const options = () => ({
    showDefaultActions: false,
    submitOnEnter: false,
    ...unref(config),
  });
  const [Form, form] = useVbenForm({
    ...options(),
    handleSubmit(values) {
      // Vben 已校验并格式化本次提交值，直接传递同一份快照。
      return events.onSubmit?.(values as T);
    },
    async handleReset() {
      await form.resetForm();
      await events.onReset?.();
    },
  });

  if (isRef(config) || isReactive(config)) {
    watch(config, () => form.setState(options()));
  }

  const api: FormApi<T> = {
    resetForm: () => form.resetForm(),
    getValues: () => form.getValues<Partial<T>>(),
    async validateAndGetValues() {
      const { valid } = await form.validate();
      return valid ? form.getValues<T>() : undefined;
    },
    setValues: (values) => form.setValues(values),
    updateSchema: (patch) => form.updateSchema(patch),
  };
  return [Form, api] as const;
}
