// 在已知边界直接退出，不关闭数据库，不运行清理或撤销租约的逻辑。
import { writeSync } from 'node:fs';
import { openReadProbe } from '@nexus/agent-runtime';

const [, , path, boundary, decision] = process.argv;
const probe = openReadProbe(path, {
  now: () => 0,
  context: () => ({
    instructions: '比较版本',
    tools: [{
      name: 'read', description: '读手册', parameters: { type: 'object' },
      async execute(input, id) {
        writeSync(1, id);
        return input.version === 'V2' ? '70℃' : undefined;
      },
    }],
  }),
  model() {
    writeSync(1, 'M');
    return JSON.parse(decision);
  },
  onEvent(event) {
    if (boundary === 'before' && event.type === 'tool-end' && event.id === 'a') process.exit(86);
  },
  async lookup() {
    if (boundary === 'stored' || notified) process.exit(86);
  },
});

let notified = false;
await probe.start('run', 'E001');
if (boundary === 'notified') {
  notified = true;
  await probe.notify('run', 'a');
}
