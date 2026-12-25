import { createApp } from './index.js';

const app = await createApp();
await app.listen(3000, '127.0.0.1');
