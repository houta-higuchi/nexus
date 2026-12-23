import type { ModalProps } from '@vben/common-ui';

import { useVbenModal } from '@vben/common-ui';

export type ModalConfig = Omit<ModalProps, 'submitting'>;

/** 每次打开独立的操作范围。异步回填前先检查 isCurrent()。 */
export interface ModalScope<T> {
  close(): Promise<void>;
  getData(): T | undefined;
  isCurrent(): boolean;
  setState(patch: ModalConfig): void;
}

type MaybeAsync<T> = Promise<T> | T;

export interface ModalEvents<T> {
  onBeforeClose?: (scope: ModalScope<T>) => MaybeAsync<boolean | void>;
  onOpened?: (scope: ModalScope<T>) => MaybeAsync<void>;
  onConfirm?: (scope: ModalScope<T>) => MaybeAsync<void>;
  onClosed?: () => MaybeAsync<void>;
}

export function useModal<T = unknown>(
  config: ModalConfig,
  events: ModalEvents<T> = {},
) {
  let current: ModalScope<T> | undefined;
  let opened = false;
  let ready = false;
  let saving = false;
  let disabled = config.confirmDisabled;
  let initialize: (() => Promise<void>) | undefined;

  const [Modal, modal] = useVbenModal({
    ...config,
    onOpened() {
      opened = true;
      void initialize?.();
    },
    async onConfirm() {
      const scope = current;
      if (!scope || !ready || disabled || saving || !events.onConfirm) return;
      saving = true;
      modal.lock();
      try {
        await events.onConfirm(scope);
      } catch {
        // 业务层已处理错误，保留输入以便重试。
      } finally {
        if (scope.isCurrent()) {
          saving = false;
          modal.unlock();
        }
      }
    },
    async onBeforeClose() {
      const scope = current;
      if (!scope) return false;
      try {
        const allowed = await events.onBeforeClose?.(scope);
        // Vben 还会 await 本回调。校验和关闭必须同步完成，避免间隙中重新打开。
        if (allowed !== false && scope.isCurrent()) {
          modal.setState({ isOpen: false });
        }
        return false;
      } catch {
        return false;
      }
    },
    onOpenChange(open) {
      if (!open) {
        current = undefined;
        initialize = undefined;
      }
    },
    async onClosed() {
      opened = false;
      try {
        await events.onClosed?.();
      } catch {
        // 错误提示由业务或请求层负责。
      }
    },
  });

  function setState(patch: ModalConfig) {
    if ('confirmDisabled' in patch) disabled = patch.confirmDisabled;
    modal.setState({ ...patch, confirmDisabled: !ready || disabled });
  }

  function open(data?: T) {
    const scope: ModalScope<T> = {
      async close() {
        if (scope.isCurrent()) await modal.close();
      },
      getData: () => data,
      isCurrent: () => current === scope,
      setState(patch) {
        if (scope.isCurrent()) setState(patch);
      },
    };
    current = scope;
    saving = false;
    ready = !events.onOpened;
    initialize = async () => {
      initialize = undefined;
      try {
        await events.onOpened?.(scope);
        if (scope.isCurrent()) {
          ready = true;
          setState({});
        }
      } catch {
        // 初始化失败时保持禁止确认，允许取消或再次 open 重试。
      }
    };
    setState({});
    modal.open();
    // 已打开时 Vben 不重复播放动画，插槽已挂载。
    if (opened) void initialize();
  }

  return [
    Modal,
    {
      close: modal.close,
      getData: () => current?.getData(),
      open,
      setState,
    },
  ] as const;
}
