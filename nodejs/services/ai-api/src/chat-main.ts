import { readFileSync } from 'node:fs';
import { createAssistantApp, assistantSession } from './index.js';

const { ASSISTANT_ISSUER, ASSISTANT_CERT, ASSISTANT_KEY } = process.env;
if (!ASSISTANT_ISSUER || !ASSISTANT_CERT || !ASSISTANT_KEY) {
  throw new Error('需配置 ASSISTANT_ISSUER、ASSISTANT_CERT 和 ASSISTANT_KEY');
}
const app = await createAssistantApp({
  session: assistantSession(ASSISTANT_ISSUER),
  https: { cert: readFileSync(ASSISTANT_CERT), key: readFileSync(ASSISTANT_KEY) },
});
await app.listen(3001, '127.0.0.1');
