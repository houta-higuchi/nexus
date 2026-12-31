import { bind } from './host.js';

export function createHost(authorized: (id: string) => boolean, port: number) {
  if (!Number.isInteger(port) || port < 1 || port > 65535) throw new RangeError('回环端口无效');
  return bind(authorized, async (parts, signal) => {
    const response = await fetch('http://127.0.0.1:' + port, {
      method: 'POST', redirect: 'error', signal, headers: { 'content-type': 'application/json' },
      body: JSON.stringify(parts),
    });
    const length = Number(response.headers.get('content-length'));
    if (!response.ok || !Number.isInteger(length) || length <= 0 || length > 2048) {
      await response.body?.cancel();
      throw new Error('回环模型不可用');
    }
    return response.json();
  });
}
