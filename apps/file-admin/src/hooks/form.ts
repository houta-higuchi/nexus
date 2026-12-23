import type { Component, MaybeRef } from 'vue';

import type { ComponentPropsMap, ComponentType } from '#/adapter/component';
import type { VbenFormProps, VbenFormSchema } from '#/adapter/form';

import { isReactive, isRef, onScopeDispose, unref, watch } from 'vue';

import { isEqual } from '@vben/utils';

import { useVbenForm } from '#/adapter/form';

// Vben 的兜底分支接受任意字符串，不能用它绕开适配器的属性检查。
type AdapterField = Extract<VbenFormSchema, { component: keyof ComponentPropsMap }>;
type OtherField = Exclude<VbenFormSchema, AdapterField>;

type Field =
  | AdapterField
  | (Omit<OtherField, 'component'> & {
      component: Component | Extract<ComponentType, `Vben${string}`>;
    });

// 仅接受适配器已注册的规则名、Zod 规则和显式清空规则的 null。
type Rule = 'required' | 'selectRequired' | Exclude<VbenFormSchema['rules'], string | undefined>;
type Dependencies = NonNullable<VbenFormSchema['dependencies']>;
type RuleArgs = Parameters<NonNullable<Dependencies['rules']>>;

export type FormSchema = Field & {
  rules?: Rule;
  dependencies?: Omit<Dependencies, 'rules'> & {
    rules?: (...args: RuleArgs) => Rule | PromiseLike<Rule>;
  };
};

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
  let stopWaiting: (() => void) | undefined;
  onScopeDispose(() => stopWaiting?.());

  const options = () => ({
    showDefaultActions: false,
    submitOnEnter: false,
    ...unref(config),
    submitOnChange: !stopWaiting && unref(config).submitOnChange,
  });
  const [Form, form] = useVbenForm({
    ...options(),
    handleSubmit(values) {
      // Vben 已校验并格式化本次提交值，直接传递同一份快照。
      return events.onSubmit?.(values as T);
    },
    async handleReset() {
      await resetForm();
      await events.onReset?.();
    },
  });

  if (isRef(config) || isReactive(config)) {
    watch(config, () => form.setState(options()));
  }

  async function resetForm() {
    // Vben 对重置也会排队自动提交。暂停到下一次输入，保留显式提交能力。
    stopWaiting?.();
    stopWaiting = undefined;
    if (unref(config).submitOnChange) form.setState({ submitOnChange: false });
    await form.resetForm();
    if (!unref(config).submitOnChange) return;
    stopWaiting = watch(
      () => form.form.values,
      () => {
        stopWaiting = undefined;
        form.setState({ submitOnChange: unref(config).submitOnChange });
      },
      { deep: true, once: true },
    );
  }

  const api: FormApi<T> = {
    resetForm,
    getValues: () => form.getValues<Partial<T>>(),
    async validateAndGetValues() {
      // Vben 在 getValues 中完成字段格式化，校验期间有改动则放弃本次提交。
      const values = await form.getValues<T>();
      const { valid } = await form.validate();
      return valid && isEqual(values, await form.getValues()) ? values : undefined;
    },
    setValues: (values) => form.setValues(values),
    updateSchema: (patch) => form.updateSchema(patch),
  };
  return [Form, api] as const;
}
