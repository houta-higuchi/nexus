import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { cpSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import test from 'node:test';

function fixture(t) {
  const dir = mkdtempSync('.boundary-');
  t.after(() => rmSync(dir, { recursive: true }));
  for (const path of ['modules/probe', 'services/ai-api', 'tsconfig.base.json']) {
    cpSync(path, dir + '/' + path, { recursive: true, filter: p => !/\/(dist|node_modules)$/.test(p) });
  }
  return {
    write: (path, code) => writeFileSync(dir + '/' + path, code),
    reject(rule) {
      const { status, stderr } = spawnSync(process.execPath, [resolve('scripts/check-deps.mjs')], {
        cwd: dir, encoding: 'utf8',
      });
      assert.equal(status, 1);
      assert.match(stderr, rule);
    },
  };
}

test('禁止跨包深层导入，即便宿主已声明实现依赖', t => {
  const project = fixture(t);
  project.write('services/ai-api/src/bad.ts', "import '@nexus/probe-core/src/index.js';");
  project.reject(/deep-import/);
});

test('禁止实现反向依赖宿主，即使仅在清单声明', t => {
  const project = fixture(t);
  project.write('modules/probe/core/package.json', JSON.stringify({
    name: '@nexus/probe-core', dependencies: { '@nexus/ai-api': 'workspace:*' },
  }));
  project.reject(/forbidden-direction/);
});

test('拒绝包内循环，包括 NodeNext 的 .js 引用', t => {
  const project = fixture(t);
  project.write('modules/probe/core/src/a.ts', "import './b.js';");
  project.write('modules/probe/core/src/b.ts', "import './a.js';");
  project.reject(/circular/);
});

test('公开契约禁止仅通过类型导出泄漏 Pi', t => {
  const project = fixture(t);
  project.write('modules/probe/contracts/src/bad.ts',
    "export type { AgentMessage } from '@earendil-works/pi-agent-core';");
  project.reject(/pi-in-contract/);
});

test('禁止包清单导出私有源码', t => {
  const project = fixture(t);
  project.write('modules/probe/contracts/package.json', JSON.stringify({
    name: '@nexus/probe-contracts', exports: { '.': './src/index.ts', './*': './src/*' },
  }));
  project.reject(/invalid-exports/);
});

test('编译前拦截仅由清单形成的跨包循环', t => {
  const project = fixture(t);
  project.write('modules/probe/contracts/package.json', JSON.stringify({
    name: '@nexus/probe-contracts', exports: './dist/index.js',
    dependencies: { '@nexus/probe-core': 'workspace:*' },
  }));
  project.reject(/workspace-cycle/);
});
