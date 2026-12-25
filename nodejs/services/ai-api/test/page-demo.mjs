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
  { fileId: 'png', versionId: 'v3', title: '扫描条 PNG' },
  { fileId: 'jpeg', versionId: 'v3', title: '扫描条 JPG' },
] : [];

export async function readPageSample(version, signal) {
  const { fileId } = version;
  if (!pageSamples.some(file => file.fileId === fileId)) return;
  const { stdout } = await promisify(execFile)(python, ['-I', root + '/sample.py', fileId], {
    signal, encoding: 'buffer', timeout: 5000,
  });
  return { ...version, bytes: stdout, type: fileId === 'pdf' ? 'application/pdf' : 'image/' + fileId };
}
