import assert from 'node:assert/strict';
import test from 'node:test';
import { openSourceConsumer } from '@nexus/knowledge-core';

test('订阅未绑定 HTTPS 服务和独立机器时不能装配', () => {
  const settings = {
    tenant: 'factory', scopeId: 'b139cb4e-c992-4dd0-89b4-a0627f70e005',
    issuer: 'https://issuer.test', authority: 'https://iam.test', origin: 'https://file.test',
    broker: 'amqps://reader:credential@example.test', queue: 'q', revision: 'r2',
    admission: 'a'.repeat(32), data: 'd'.repeat(32), reconcileData: 'r'.repeat(32),
    index: { clientId: 'index', secret: 'i'.repeat(32) },
    worker: { clientId: 'worker', secret: 's'.repeat(32) }, bases: [],
  };
  for (const patch of [{ origin: 'http://file.test' }, { origin: 'https://test@file.test' },
    { worker: settings.index }, { data: settings.admission },
    { reconcileData: settings.data }, { reconcileData: undefined }, { broker: 'amqp://reader:credential@example.test' },
    { tenant: '' }, { scopeId: '*' }, { issuer: 'https://iam.test/other' }]) {
    assert.throws(() => openSourceConsumer('postgres://localhost/test', { ...settings, ...patch }), /无效/);
  }
});
