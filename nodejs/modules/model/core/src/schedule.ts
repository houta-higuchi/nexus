import { ModelLimit } from '@nexus/model-contracts';

const priorities = ['interactive', 'analysis', 'index', 'backfill'] as const;
export type Priority = typeof priorities[number];

interface Waiting {
  rank: number;
  admit(): boolean;
}

// 按优先级及入队顺序争取空位。每等待一秒抵消一级优先级差距。
export function createQueue(waitMs: number) {
  const waiting = new Set<Waiting>();

  function drain() {
    for (const job of [...waiting].sort((a, b) => a.rank - b.rank)) {
      if (job.admit()) waiting.delete(job);
    }
  }

  return function schedule<T>(priority: Priority, available: () => boolean,
                              start: () => Promise<T>, signal?: AbortSignal) {
    return new Promise<T>((resolve, reject) => {
      const job: Waiting = {
        rank: Date.now() + 1000 * priorities.indexOf(priority),
        admit() {
          try {
            signal?.throwIfAborted();
            if (!available()) return false;
            remove();
            resolve(start().finally(drain));
          } catch (error) {
            remove();
            reject(error);
          }
          return true;
        },
      };
      function remove() {
        waiting.delete(job);
        signal?.removeEventListener('abort', abort);
        clearTimeout(timer);
      }
      function abort() {
        remove();
        reject(signal?.reason ?? new ModelLimit());
      }
      const timer = setTimeout(abort, waitMs);
      signal?.addEventListener('abort', abort, { once: true });
      waiting.add(job);
      drain();
    });
  };
}
