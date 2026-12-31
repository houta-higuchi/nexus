import { setTimeout as delay } from 'node:timers/promises';
import { calls, openDemo, syntheticReader } from './task-demo.mjs';

const { store } = await openDemo();
const mode = process.argv[2];
try {
  do {
    const jobs = await store.jobs();
    const job = jobs.find(item => item.share === calls[1].share && item.fileId === 'B');
    if (job) {
      // 演示用合成处理耗时，自动化用受控信号固定就绪边界。
      const ready = mode === 'ready' || (!mode && Date.now() - job.created.getTime() >= 15000);
      const worker = syntheticReader(ready);
      await store.notify(worker, calls[1]);
      if (mode) {
        if (ready) await store.notify(worker, calls[1]);
        process.send?.(ready ? 'completed' : 'waiting');
        if (ready) break;
        await new Promise(resolve => process.once('message', resolve));
      }
    }
    await delay(500);
  } while (true);
} finally {
  await store.close();
}
