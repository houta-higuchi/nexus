import { globSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { cruise } from 'dependency-cruiser';

const readJson = path => JSON.parse(readFileSync(path, 'utf8'));
const paths = globSync(['modules/*/*/package.json', 'packages/*/package.json', 'services/*/package.json']);
const packages = paths.map(path => ({ dir: dirname(path), ...readJson(path) }));
const byName = new Map(packages.map(pkg => [pkg.name, pkg]));
const owner = file => packages.find(pkg => file.startsWith(pkg.dir + '/'));

function reject(rule, from, to) {
  console.error(`${rule}: ${from} -> ${to}`);
  process.exitCode = 1;
}

function checkPi(pkg, name) {
  if (pkg.dir.endsWith('/contracts') && /^@(earendil-works|mariozechner)\/pi-/.test(name)) {
    reject('pi-in-contract', pkg.name, name);
  }
}

function checkDirection(from, to) {
  if (to.dir.startsWith('services/') ||
      (to.dir.endsWith('/core') && !from.dir.startsWith('services/')) ||
      (from.dir.startsWith('packages/') && to.dir.startsWith('modules/'))) {
    reject('forbidden-direction', from.name, to.name);
  }
}

function isCompiledEntry(entry) {
  if (typeof entry === 'string') {
    return entry.startsWith('./dist/') && !entry.includes('..') && !entry.includes('*');
  }
  return entry && Object.keys(entry).length > 0 && Object.values(entry).every(isCompiledEntry);
}

const graph = new Map();
for (const pkg of packages) {
  graph.set(pkg.name, []);
  const entry = pkg.exports?.['.'] ?? pkg.exports;
  if (!isCompiledEntry(entry) || Object.keys(pkg.exports).some(key => key.startsWith('./'))) {
    reject('invalid-exports', pkg.name, 'expected compiled root entry');
  }
  const ts = readJson(join(pkg.dir, 'tsconfig.json'));
  const refs = (ts.references ?? []).map(ref => join(pkg.dir, ref.path));
  for (const [name, version] of Object.entries({ ...pkg.dependencies, ...pkg.devDependencies, ...pkg.peerDependencies })) {
    checkPi(pkg, name);
    const target = byName.get(name);
    if (!target) continue;
    graph.get(pkg.name).push(name);
    checkDirection(pkg, target);
    if (version !== 'workspace:*' || !refs.includes(target.dir)) reject('workspace-reference', pkg.name, name);
  }
}

const visited = new Set();
function visit(name, chain) {
  if (chain.includes(name)) return reject('workspace-cycle', chain.join(' -> '), name);
  if (visited.has(name)) return;
  visited.add(name);
  for (const target of graph.get(name)) visit(target, [...chain, name]);
}
for (const name of graph.keys()) visit(name, []);

// 扫描编译前的 import type。首次构建前 dist 不存在，工作区包按清单名解析。
const { output } = await cruise(packages.map(pkg => join(pkg.dir, 'src')), {
  outputType: 'json',
  tsPreCompilationDeps: true,
  doNotFollow: { path: '(^|/)(node_modules|dist)/' },
}, { extensionAlias: { '.js': ['.ts', '.js'] } });

for (const { source, dependencies } of JSON.parse(output).modules) {
  const from = owner(source);
  if (!from) continue;
  for (const { module: specifier, circular } of dependencies) {
    if (circular) reject('circular', source, specifier);
    const name = specifier.split('/').slice(0, specifier.startsWith('@') ? 2 : 1).join('/');
    checkPi(from, name);
    if (specifier.startsWith('.') && owner(join(dirname(source), specifier)) !== from) {
      reject('deep-import', source, specifier);
    }
    const target = byName.get(name);
    if (!target) continue;
    if (name !== specifier) reject('deep-import', source, specifier);
    if (from !== target) {
      checkDirection(from, target);
      if (!from.dependencies?.[name]) reject('undeclared-dependency', source, name);
    }
  }
}
