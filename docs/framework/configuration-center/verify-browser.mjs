import { execFileSync } from 'node:child_process';
import { readFileSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseEnv } from 'node:util';

const example = parseEnv(readFileSync(join(import.meta.dirname, 'iam-api.env.example'), 'utf8'));
const options = ['Enabled', 'ServerUrl', 'NamespaceId', 'Group', 'DataId', 'TimeoutSeconds'];
if (Object.keys(example).length !== options.length ||
    !options.every(key => example['Nacos__' + key]) ||
    example.Nacos__ServerUrl !== 'https://config.example.invalid/nacos') {
  throw new Error('IAM API 示例只能使用无凭据的服务端参数和示例地址');
}

// 用测试标记模拟服务端环境被误传给前端构建的情况。
const markers = {
  Nacos__ServerUrl: 'https://marker-host.invalid/nacos',
  Nacos__Username: 'marker-account-1437',
  Nacos__Password: 'marker-password-5248',
  Audit__RetentionDays: '91746052',
  Nacos__RawConfig: '{"Audit":{"RetentionDays":91746052}}',
};
const forbidden = [
  new URL(markers.Nacos__ServerUrl).hostname, markers.Nacos__Username,
  markers.Nacos__Password, markers.Audit__RetentionDays,
];

function check(file) {
  const text = readFileSync(file, 'utf8');
  if (/nacos|\/v3\/client\/cs\/config/i.test(text) || forbidden.some(value => text.includes(value))) {
    throw new Error('前端含有 Nacos 引用或服务端配置标记 ' + file);
  }
}

for (const app of ['iam-admin', 'file-admin', 'sso']) {
  const cwd = resolve(import.meta.dirname, '../../../apps', app);
  const inputs = ['package.json', 'pnpm-lock.yaml', 'vite.config.ts',
    ...readdirSync(cwd).filter(name => name === '.env' || name.startsWith('.env.'))];
  for (const file of inputs) check(join(cwd, file));

  if (!process.argv.includes('--check-dist')) {
    execFileSync('corepack', ['pnpm', 'build'], {
      cwd, env: { ...process.env, ...example, ...markers }, stdio: 'inherit',
    });
  }

  const dist = join(cwd, 'dist');
  const files = readdirSync(dist, { recursive: true, withFileTypes: true }).filter(file => file.isFile());
  if (!files.some(file => file.name === 'index.html' && file.parentPath === dist)) {
    throw new Error(app + ' 缺少 dist/index.html');
  }
  for (const file of files) check(join(file.parentPath, file.name));
  console.log(app, files.length, '个文件通过检查');
}
