import test from 'node:test';
import assert from 'node:assert/strict';
import { createSkillReleases } from '@nexus/skill-core';

const actor = { sub: 'manager', permissions: ['AiAdmin.Access', 'AiAdmin.Skills.Manage'] };
const target = { assistantId: 'repair', tools: [{ name: 'device_query', version: '1' }] };
const draft = {
  files: { 'SKILL.md': '---\nname: diagnose\ndescription: 故障诊断\n---\n核对设备' },
  assistantIds: ['repair'], required: ['device_query'],
};

test('测试及启用时检查必需工具，版本变化须重测，拒绝脚本命令', () => {
  const skills = createSkillReleases();
  const change = (action, revision, targets, extra) =>
    skills.change(actor, { name: 'diagnose', action, revision, ...extra }, targets);
  assert.throws(() => change('execute', 0, [target], { script: 'run' }), { status: 400 });
  assert.throws(() => change('save', 0, [target], { draft: { ...draft, script: 'run' } }), { status: 400 });
  change('save', 0, [target], { draft });
  assert.throws(() => change('test', 1, [{ ...target, tools: [] }]), { status: 409 });
  change('test', 1, [target]);
  assert.throws(() => change('publish', 2, []), { status: 409 });
  assert.throws(() => change('publish', 2, [{ ...target, tools: [{name: 'device_query', version: '2'}] }]), { status: 409 });
  change('publish', 2, [target]);
  assert.deepEqual(skills.list('repair', []), []);
  assert.throws(() => skills.load('repair', [], 'diagnose'), { status: 403 });
  assert.equal(skills.load('repair', target.tools, 'diagnose').instructions, '核对设备');
});
