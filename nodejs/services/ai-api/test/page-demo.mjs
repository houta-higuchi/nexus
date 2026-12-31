import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
import { createPageParser } from '@nexus/knowledge-core';

const root = process.env.NEXUS_PAGE_READER;
const python = root + '/.venv/bin/python';
export const pageParser = root && createPageParser({
  python, script: root + '/reader.py', tessdata: process.env.TESSDATA_PREFIX,
});
export const pageSamples = pageParser ? [
  { fileId: 'pdf', versionId: 'v3', title: '图文手册' },
  { fileId: 'logo', versionId: 'v3', title: '标志手册' },
  { fileId: 'photo', versionId: 'v3', title: '设备照片手册' },
  { fileId: 'drawing', versionId: 'v3', title: '接线图手册' },
  { fileId: 'partial', versionId: 'v3', title: '部分扫描手册' },
  { fileId: 'scan', versionId: 'v3', title: '纯扫描手册' },
  { fileId: 'png', versionId: 'v3', title: '扫描条 PNG' },
  { fileId: 'jpeg', versionId: 'v3', title: '扫描条 JPG' },
] : [];

// 冷启动 Python 和构造合成来源属于样本准备，不能占用读取任务的租期。
export async function preparePageSamples() {
  if (!pageParser) return;
  const { stdout } = await promisify(execFile)(python, ['-I', root + '/sample.py', 'bundle'], {
    timeout: 30000, maxBuffer: 1024 ** 2,
  });
  const files = JSON.parse(stdout);
  return (version, signal) => {
    signal.throwIfAborted();
    const { fileId, versionId } = version;
    const bytes = files[fileId + '/' + versionId];
    if (!bytes) return;
    const type = ['png', 'jpeg'].includes(fileId) ? 'image/' + fileId : 'application/pdf';
    return { ...version, bytes: Buffer.from(bytes, 'base64'), type };
  };
}
