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

function publish(skills, name, options, revision = 0, tools = target.tools) {
  const files = { 'SKILL.md': draft.files['SKILL.md'].replace('diagnose', name) };
  for (const action of ['save', 'test', 'publish']) {
    skills.change(actor, { name, action, revision: revision++,
      ...action === 'save' && { draft: { ...draft, files, ...options } },
    }, [{ ...target, tools }]);
  }
}

test('必需版本失效立即拒绝，可选工具缺失明确降级，授权变化不能扩大或延续已装载能力', () => {
  const skills = createSkillReleases();
  const manual = { name: 'manual_query', version: '2' };
  const tools = [...target.tools, manual];
  publish(skills, 'diagnose', { optional: ['manual_query', 'missing'] }, 0, tools);
  const run = skills.compose('repair', target.tools, '设备', 'diagnose');
  assert.deepEqual(run.tools, target.tools);
  assert.match(run.notice, /降级.*manual_query.*missing/);
  assert.throws(() => run.verify([]), { status: 403 });
  assert.throws(() => skills.compose('repair', [], '设备', 'diagnose'), { status: 403 });
  const second = skills.compose('repair', tools, '设备', 'diagnose');
  assert.deepEqual(second.tools, tools);
  assert.throws(() => second.verify(target.tools), { status: 403 });
});

test('互斥方法同时命中请求澄清，不选择方法或授予工具，用户指定后只用该组的指定方法', () => {
  const skills = createSkillReleases();
  const options = { trigger: '设备', group: 'diagnosis' };
  publish(skills, 'diagnose', options);
  publish(skills, 'inspect', options);
  const conflict = skills.compose('repair', target.tools, '设备');
  assert.match(conflict.clarification, /请.*选择.*diagnose.*inspect/);
  assert.deepEqual(conflict.refs, []);
  assert.deepEqual(conflict.tools, []);
  assert.deepEqual(skills.compose('repair', target.tools, '设备', 'inspect').refs, [{ name: 'inspect', version: 1 }]);
});

test('回滚复查原绑定的必需版本，停用和恢复均检查修订，旧执行不随恢复复活', () => {
  const skills = createSkillReleases();
  publish(skills, 'diagnose', { trigger: '*' });
  const run = skills.compose('repair', target.tools, '其他问题');
  const disable = { action: 'disable', name: 'diagnose', revision: 3 };
  const restore = { action: 'rollback', name: 'diagnose', revision: 4, version: 1 };
  skills.change(actor, disable, []);
  assert.throws(() => skills.change(actor, disable, []), { status: 409 });
  assert.throws(() => skills.change(actor, restore, [{ ...target, tools: [{ name: 'device_query', version: '2' }] }]), { status: 409 });
  assert.equal(skills.compose('repair', target.tools, '其他问题'), undefined);
  skills.change(actor, restore, [target]);
  assert.throws(() => run.verify(target.tools), { status: 403 });
  skills.compose('repair', target.tools, '其他问题').verify(target.tools);
});
