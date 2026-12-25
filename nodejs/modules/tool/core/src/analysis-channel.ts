import { randomUUID } from 'node:crypto';
import { createInterface } from 'node:readline';
import type { Readable, Writable } from 'node:stream';
import type { AnalysisRunner } from './analysis.js';

// Trusted, private, line-delimited JSON channel. The deployment owns both streams.
export function connectAnalysisRunner(input: Readable, output: Writable, image: string): Promise<AnalysisRunner> {
  type Result = Awaited<ReturnType<AnalysisRunner['analyze']>>;
  const pending = new Map<string, (result: Result) => void>();
  const lines = createInterface({ input });
  let online = false;
  const unavailable = { reason: 'unavailable' };
  const runner: AnalysisRunner = {
    image,
    healthy: () => online,
    async analyze(job, signal) {
      if (!online) return unavailable;
      if (signal.aborted) return { reason: 'cancelled' };
      if (pending.size >= 2) return { reason: 'concurrency_limit' };
      return new Promise<Result>(resolve => {
        const id = randomUUID();
        const cancel = () => output.write(JSON.stringify({ id, cancel: true }) + '\n');
        pending.set(id, result => {
          pending.delete(id);
          signal.removeEventListener('abort', cancel);
          resolve(result);
        });
        signal.addEventListener('abort', cancel, { once: true });
        output.write(JSON.stringify({ ...job, id }) + '\n');
      });
    },
  };
  return new Promise(resolve => {
    const stop = () => {
      clearTimeout(timeout);
      online = false;
      for (const done of pending.values()) done(unavailable);
      resolve(runner);
      lines.close();
    };
    const timeout = setTimeout(stop, 60_000);
    lines.on('close', stop);
    lines.on('error', stop);
    output.on('error', stop);
    lines.on('line', line => {
      try {
        const result = JSON.parse(line);
        if (!online) {
          if (result.image !== image || !/^sha256:[0-9a-f]{64}$/.test(image)) return stop();
          clearTimeout(timeout);
          online = true;
          resolve(runner);
          return;
        }
        const done = pending.get(result.id);
        if (!done || typeof result.reason !== 'string' || result.reason === 'unavailable'
          || (result.reason === 'success' && result.image !== image)) return stop();
        done(result);
      } catch {
        stop();
      }
    });
  });
}
