import { randomUUID } from 'node:crypto';

export interface Version { fileId: string; versionId: string }
export type LaunchFile = Version & { title: string };
interface Context { sub: string; source: string; target: string; files: Version[] }

function invalid(): never {
  throw new Error('请重新选择资料');
}

function identifier(id: unknown) {
  return typeof id === 'string' && /^[A-Za-z0-9_.-]{1,128}$/.test(id);
}

// 仅合成宿主注入。调用者为可信来源后端，浏览器无法签发上下文或指定主体。
export function syntheticLaunches(title: (sub: string, file: Readonly<Version>) => string | undefined, now = Date.now) {
  const issued = new Map<string, Context & { expires: number }>();

  function resolve(sub: string, files: Version[]): LaunchFile[] {
    return files.map(({ fileId, versionId }) => {
      if (!identifier(fileId) || !identifier(versionId)) invalid();
      const name = title(sub, Object.freeze({ fileId, versionId }));
      if (typeof name !== 'string' || !name.trim() || name.length > 256) invalid();
      return { fileId, versionId, title: name };
    });
  }

  function trusted(context: Context) {
    return context.source === 'File' && context.target === 'Assistant' && identifier(context.sub);
  }

  return {
    issue(context: Context) {
      const { files, sub } = context;
      if (!trusted(context) || !Array.isArray(files) || !files.length || files.length > 2 ||
          new Set(files.map(f => f.fileId)).size !== files.length) invalid();
      const versions = resolve(sub, files).map(({ fileId, versionId }) => ({ fileId, versionId }));
      const time = now();
      for (const [key, row] of issued) if (row.expires <= time) issued.delete(key);
      if (issued.size >= 1000) invalid();
      const id = randomUUID();
      issued.set(id, { ...context, files: versions, expires: time + 120_000 });
      return id;
    },
    open(sub: string, id: string) {
      const context = issued.get(id);
      if (!context || !trusted(context) || sub !== context.sub || !(now() < context.expires)) invalid();
      return resolve(sub, context.files);
    },
    resolve,
  };
}
