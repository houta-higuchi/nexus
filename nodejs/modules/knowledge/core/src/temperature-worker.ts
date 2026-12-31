import { parentPort, workerData } from 'node:worker_threads';
import { measureTemperature, type ManifestFile } from './manifest.js';
import { tableParser } from './table.js';

const { file, bytes, limit }: { file: ManifestFile; bytes: Uint8Array; limit: number } = workerData;
try {
  const table = tableParser.parse({ ...file, title: file.fileId, type: 'text/csv;charset=utf-8', bytes },
    new AbortController().signal);
  parentPort!.postMessage(measureTemperature(file, table, value => value > limit));
} catch {
  parentPort!.postMessage('failed');
} finally {
  bytes.fill(0);
}
