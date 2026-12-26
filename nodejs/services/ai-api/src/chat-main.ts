import { readFileSync } from 'node:fs';
import { createAssistantApp, personalSession } from './index.js';

function required(name: string) {
  const value = process.env[name];
  if (!value?.trim()) throw new Error('需配置 ' + name);
  return value;
}

const app = await createAssistantApp({
  session: personalSession({
    issuer: required('ASSISTANT_ISSUER'), authority: required('ASSISTANT_AUTHORITY'),
    credential: required('ASSISTANT_SERVICE_CREDENTIAL'), revision: required('ASSISTANT_REVISION'),
  }),
  https: { cert: readFileSync(required('ASSISTANT_CERT')), key: readFileSync(required('ASSISTANT_KEY')) },
});
await app.listen(3001, '127.0.0.1');
