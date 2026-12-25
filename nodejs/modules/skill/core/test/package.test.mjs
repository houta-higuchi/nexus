import test from 'node:test';
import assert from 'node:assert/strict';
import { readPackage } from '@nexus/skill-core';

const files = {
  'SKILL.md': '---\nname: check-e001\ndescription: >-\n  故障分析\n---\n查阅[说明](references/guide.md)',
  'references/guide.md': '记录缺失值',
  'assets/form.txt': '缺失数',
};

test('标准目录只接受同名 YAML、非空正文与包内受限静态资料', () => {
  assert.deepEqual(readPackage('check-e001', files), {
    description: '故障分析', instructions: '查阅[说明](references/guide.md)',
  });
  for (const name of ['Check', '..', 'a--b', '-a', 'a-', 'a'.repeat(65)]) {
    assert.throws(() => readPackage(name, { 'SKILL.md': '---\nname: '+name+'\ndescription: d\n---\nx' }));
  }
  assert.throws(() => readPackage('other', files));
  for (const change of [
    x => x.replace('description', 'run'),
    x => x + '\n[截断](assets/missing.txt',
    x => x.replace('>-\n  故障分析', 'false'),
    x => x.replace('name:', 'name: first\nname:'),
    x => x.replace('故障分析', '  '),
    x => x.replace('查阅[说明](references/guide.md)', ''),
    ...['../secret', '/etc/passwd', 'assets/../secret', 'references/absent.md',
      'https://host', '%2e%2e/secret', 'scripts/start.sh', 'assets\\form.txt']
      .map(target => x => x.replace('references/guide.md', target)),
  ]) {
    assert.throws(() => readPackage('check-e001', { ...files, 'SKILL.md': change(files['SKILL.md']) }));
  }
  for (const path of ['scripts/start.sh', 'assets/a.js', 'references/a.svg', 'assets/../a.txt']) {
    assert.throws(() => readPackage('check-e001', { ...files, [path]: 'run' }));
  }
  for (const text of ['[a](../../etc)', 'x'.repeat(65536), '\0', '[a]: ../outside']) {
    assert.throws(() => readPackage('check-e001', { ...files, 'references/guide.md': text }));
  }
});
