// 由隔离测试通过标准输入提供一次性密钥。
import { readFileSync } from 'node:fs';

const { settings, key, cert } = JSON.parse(readFileSync(0, 'utf8'));
const { application } = settings;
if (!['Assistant', 'AiAdmin'].includes(application)) throw Error('站点未登记');
const { default: start } = settings.launch ? await import('./file-launch.mjs') : application === 'Assistant' && settings.module === 'History'
  ? await import('./history.mjs') : await import('./' + application + '.mjs');
const app = await start({
  settings, https: { key: Buffer.from(key), cert: Buffer.from(cert) },
});
await app.listen(settings.launch?.port ?? 0, '127.0.0.1');
console.log(app.getHttpServer().address().port);
