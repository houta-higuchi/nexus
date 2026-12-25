import assert from 'node:assert/strict';
import { test } from 'node:test';

import { validGroup } from '../src/views/roles/config/conditions.ts';

test('项目成员是独立的关系条件，项目与工厂条件必须先选择有效引用', () => {
  const member = { type: 'relation', name: 'projectMember' };
  const option = { type: 'comparison', field: 'projectId', operator: 'eq', value: '' };
  const group = { type: 'and', children: [member, option] };
  assert.equal(validGroup(group), false);
  option.value = '93f7732e-8904-4235-ba04-6019728ff534';
  assert.equal(validGroup(group), true);
  option.field = 'organizationId';
  option.value = '';
  assert.equal(validGroup(group), false);
});

test('可选条件按服务端公布的业务能力展示', async () => {
  const { comparisonsFor } = await import('../src/views/roles/config/conditions.ts');
  const labels = catalog => comparisonsFor(catalog).map(o => o.label);
  assert.ok(!labels({}).includes('指定项目'));
  const choices = labels({ list: ['projectId', 'projectMember'] });
  assert.ok(choices.includes('指定项目'));
  assert.ok(choices.includes('本人参与项目'));
  assert.ok(!choices.includes('指定工厂'));
});
