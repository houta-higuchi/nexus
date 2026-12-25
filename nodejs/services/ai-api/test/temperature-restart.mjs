import { fixture, question, firstDay } from './temperature-fixture.mjs';

// 在独立进程完成第一份登记，第二份超过修复上限后退出。
const f = await fixture(null, undefined, { registryPath: process.argv[2], maxRepairs: 1 });
try {
  f.failures = [null, 'syntax_error', 'type_error'];
  const response = await f.post({ ...question, comparison: firstDay });
  process.send({ status: response.status, ...await response.json(), calls: f.calls.length });
} finally {
  await f.close();
}
