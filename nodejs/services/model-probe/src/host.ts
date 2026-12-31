import { ModelUnavailable, type ModelSession } from '@nexus/model-contracts';
import { createModelSession, type ModelAttempt } from '@nexus/model-core';

export type Transport = (parts: ModelAttempt['parts'], signal: AbortSignal) => Promise<unknown>;

// 只供本机合成用例。Model 在调用传输适配器之前逐次检查数据等级与部署权限。
export function bind(authorized: (id: string) => boolean, send: Transport): ModelSession<{ text: string }> {
  return createModelSession({
    purpose: 'inference', revision: 'demo-v1', selection: 'fast', authorized, notify() {},
    routes: [{ purpose: 'inference', selection: 'fast', deployments: ['demo'] }],
    deployments: [{ id: 'demo', model: 'demo', provider: 'synthetic', zone: 'dedicated',
      levels: ['Public'], capabilities: ['text'], maxInputBytes: 1024 }],
    async send({ parts }, signal) {
      const timeout = AbortSignal.timeout(5000);
      const abort = signal ? AbortSignal.any([timeout, signal]) : timeout;
      try {
        const result = await send(parts, abort);
        abort.throwIfAborted();
        if (result && typeof result === 'object' && 'text' in result &&
            typeof result.text === 'string' && result.text.length > 0 && result.text.length <= 256) {
          return { text: result.text };
        }
      } catch {
        signal?.throwIfAborted();
      }
      throw new ModelUnavailable();
    },
  });
}
