// Isolated hosts own a private fixture directory. Keep the audit separate from step traces.
import { closeSync, fsyncSync, openSync, writeFileSync } from 'node:fs';
import { randomUUID } from 'node:crypto';
import { join } from 'node:path';

export function openDeliveryReceiver(directory) {
  const path = join(directory, 'delivery-' + randomUUID() + '.jsonl');
  const fd = openSync(path, 'ax', 0o600);
  return {
    path,
    audit(event) {
      writeFileSync(fd, JSON.stringify(event) + '\n');
      fsyncSync(fd);
    },
    close() { closeSync(fd); },
  };
}
