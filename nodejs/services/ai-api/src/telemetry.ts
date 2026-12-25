import { channel } from 'node:diagnostics_channel';

const log = channel('nexus.ai.log');
const duration = channel('nexus.ai.duration');

// 本地订阅者仅收到有限枚举与数值。诊断和计量另由有权入口查询。
export function observeAttempt(stage: 'model' | 'tool', succeeded: boolean, durationMs: number) {
  const outcome = succeeded ? 'success' : 'failure';
  const seconds = durationMs / 1000;
  log.publish({ stage, outcome, durationMs });
  duration.publish({ stage, outcome, seconds });
}
