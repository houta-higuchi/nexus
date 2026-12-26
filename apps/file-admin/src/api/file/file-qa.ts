import { z } from '@vben/common-ui';
import { fileRequest } from './index';
import { uuid, versionKey } from './version-grants';

const metadata = versionKey.extend({
  fileName: z.string().min(1), version: z.number().int().positive(), type: z.string().min(1),
}).strict();
const choices = z.object({ items: z.array(metadata).max(50), nextCursor: z.string().nullable() }).strict();
const receipt = z.object({ launchId: uuid, expiresAt: z.string().min(1) }).strict();
export type Choice = z.infer<typeof metadata>;

export async function loadChoices(file?: string, cursor?: string) {
  const path = file ? `files/${uuid.parse(file)}/qa/versions` : 'qa/files';
  return choices.parse(await fileRequest(path + (cursor ? '?cursor=' + encodeURIComponent(cursor) : '')));
}

export async function assistantHome() {
  for (let page = 1; ; page++) {
    const response = await fetch('/bff/user/apps?page=' + page, { cache: 'no-store', redirect: 'error' });
    if (!response.ok) throw Error();
    const apps = z.array(z.object({ code: z.string(), home: z.string() })).parse(await response.json());
    const app = apps.find(item => item.code === 'Assistant');
    if (app) {
      const root = new URL(app.home);
      if (root.protocol !== 'https:' || root.href !== root.origin + '/') throw Error();
      return root;
    }
    if (apps.length < 50) throw Error();
  }
}

export type SelectedChoice = Choice & { selection: 'current' | 'fixed' };

export async function launchFiles(rows: SelectedChoice[], requestId: string) {
  return receipt.parse(await fileRequest('assistant-launches', 'POST', {
    requestId, items: rows.map(({ fileId, versionId, selection }) => ({ fileId, versionId, selection })),
  }));
}
