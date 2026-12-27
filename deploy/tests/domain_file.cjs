const assert = require('node:assert/strict');
const fs = require('node:fs');
const { browser, homes, login, switchApp, api, revoke, registrations, change, withHomes } = require('./domain_sso.cjs');

const files = '/api/file/files';
const digest = data => require('node:crypto').createHash('sha256').update(data).digest('hex');

async function download(page, path, expected, headers = {}, suffix) {
  const result = await page.evaluate(async ({path, headers}) => {
    const response = await fetch(path, {headers, cache:'no-store', redirect:'manual'});
    const bytes = await response.arrayBuffer();
    const hash = await crypto.subtle.digest('SHA-256', bytes);
    return {status:response.status, etag:response.headers.get('etag'), size:bytes.byteLength,
      range:response.headers.get('content-range'),
      digest:Array.from(new Uint8Array(hash), n => n.toString(16).padStart(2, '0')).join('')};
  }, {path, headers});
  assert.equal(result.status, suffix ? 206 : 200);
  assert.equal(result.etag, expected.etag);
  assert.equal(result.range, suffix ? 'bytes 4-9/10' : null);
  assert.equal(result.size, suffix ? suffix.length : expected.size);
  assert.equal(result.digest, suffix ? digest(suffix) : expected.digest);
  if (!suffix) console.log('Download v' + expected.version, result.size, result.digest);
}

async function partial(page, path, expected, etag, suffix) {
  const headers = {Range:'bytes=4-'};
  if (etag) headers['If-Range'] = etag;
  await download(page, path, expected, headers, suffix);
}

async function write(page, text, metadata, expected, anonymous = false) {
  const {status, value} = await page.evaluate(async ({files, text, metadata, anonymous}) => {
    const body = new FormData();
    body.append('metadata', JSON.stringify({requestId:crypto.randomUUID(), ...metadata}));
    body.append('file', new Blob([text], {type:'text/plain'}), crypto.randomUUID() + '.txt');
    const response = await fetch(files, {method:'POST', headers:{'X-Nexus-CSRF':'1'}, body,
      credentials:anonymous ? 'omit' : 'same-origin', redirect:'manual'});
    return {status:response.status, value:response.ok && await response.json()};
  }, {files, text, metadata, anonymous});
  assert.equal(status, expected);
  return value;
}

async function upload(page, text, metadata = {}) {
  const value = await write(page, text, metadata, 200);
  assert.equal(value.status, 'Completed');
  assert.equal(value.size, Buffer.byteLength(text));
  assert.equal(value.version, metadata.fileId ? 2 : 1);
  const record = {...value, digest:digest(text), etag:'"' + value.versionId + '"'};
  await download(page, files + '/' + record.fileId + '/download', record);
  return record;
}

async function seed(page, v1 = 'abcdefghij', v2 = '1234567890') {
  await ready(page);
  const first = await upload(page, v1);
  const current = await upload(page, v2, {fileId:first.fileId, baseVersion:1});
  assert.equal(first.fileId, current.fileId);
  assert.deepEqual([first.version, current.version], [1, 2]);
  assert.notEqual(first.versionId, current.versionId);
  return {first, current};
}

// Only probe readiness with a read. Keep the business assertions and every write single-shot.
async function ready(page) {
  for (let attempt = 1; ; attempt++) {
    const status = await page.evaluate(async path => (await fetch(path)).status, files);
    if (status === 200) return;
    assert([503, 504].includes(status) && attempt < 4, 'File list unavailable');
    await new Promise(resolve => setTimeout(resolve, 1500));
  }
}

async function verify(page, { first, current }) {
  const root = files + '/' + first.fileId;
  const versions = await api(page, root + '/versions');
  assert.equal(versions.total, 2);
  assert.deepEqual(versions.items.map(item => item.versionId), [current.versionId, first.versionId]);
  const latest = root + '/download';
  const pinned = root + '/versions/' + first.versionId + '/download';
  await download(page, latest, current);
  await download(page, pinned, first);
  return { latest, pinned };
}

async function verifyRanges(page, versions) {
  const { current, first } = versions;
  const { latest, pinned } = await verify(page, versions);
  await partial(page, latest, current, undefined, '567890');
  await partial(page, latest, current, current.etag, '567890');
  await partial(page, pinned, first, first.etag, 'efghij');
  await download(page, latest, current, {Range:'bytes=4-', 'If-Range':first.etag});
  console.log('Range and matching If-Range 206, stale validator 200 with complete v2');
}

async function denials(config, admin, page, issuer, iam, file, baseline) {
  const {current} = baseline;
  const check = async (tab, status) => {
    await write(tab, 'new file', {}, status, status === 401);
    await write(tab, 'new version', {fileId:current.fileId, baseVersion:2}, status, status === 401);
    const listing = await api(page, files);
    assert.equal(listing.total, 1);
    assert.equal(listing.items[0].versionId, current.versionId);
    const versions = await api(page, files + '/' + current.fileId + '/versions');
    assert.equal(versions.total, 2);
    assert.deepEqual(versions.items.map(v => v.versionId), [current.versionId, baseline.first.versionId]);
    console.log('New file and append rejected', status, 'one file, two versions unchanged');
  };
  await check(page, 401);
  const visitor = await page.context().browser().newContext();
  visitor.setDefaultTimeout(180000);
  try {
    const user = await login(visitor, issuer, iam, config.reader, undefined, 'invited');
    const limited = await switchApp(user, file);
    await api(limited, files);
    await revoke(admin, 'invited');
    await check(limited, 403);
  } finally {
    await visitor.close();
  }
}

async function singleVersion(page, record) {
  assert.equal(record.status, 'Completed');
  assert.equal(record.version, 1);
  const history = await api(page, files + '/' + record.fileId + '/versions');
  assert.equal(history.total, 1);
  assert.deepEqual(history.items.map(item => item.versionId), [record.versionId]);
}

async function ordinary(page) {
  const result = await page.evaluate(async path => {
    // Generate a PNG larger than the normal 1 MiB request limit.
    const canvas = document.createElement('canvas');
    canvas.width = 1024;
    canvas.height = 512;
    const ctx = canvas.getContext('2d');
    const image = ctx.createImageData(canvas.width, canvas.height);
    for (let i = 0; i < image.data.length; i += 65536) {
      crypto.getRandomValues(image.data.subarray(i, i + 65536));
    }
    ctx.putImageData(image, 0, 0);
    const png = await new Promise(resolve => canvas.toBlob(resolve, 'image/png'));
    const hash = await crypto.subtle.digest('SHA-256', await png.arrayBuffer());
    const body = new FormData();
    body.append('file', png, crypto.randomUUID() + '.png');
    body.append('metadata', JSON.stringify({requestId:crypto.randomUUID()}));
    const response = await fetch(path, {method:'POST', headers:{'X-Nexus-CSRF':'1'}, body});
    return {status:response.status, size:png.size, value:response.ok && await response.json(),
      digest:Array.from(new Uint8Array(hash), n => n.toString(16).padStart(2, '0')).join('')};
  }, files);
  assert.equal(result.status, 200);
  assert.equal(result.value.size, result.size);
  return {...result.value, etag:'"' + result.value.versionId + '"', digest:result.digest};
}

async function thumbnail(page, {fileId, versionId}) {
  const path = files + '/' + fileId + '/versions/' + versionId + '/thumbnail?size=small';
  const size = await page.evaluate(async path => {
    for (let attempt = 0; attempt < 60; attempt++) {
      const response = await fetch(path, {cache:'no-store'});
      if (response.status === 200) {
        const bitmap = await createImageBitmap(await response.blob());
        return [bitmap.width, bitmap.height];
      }
      if (response.status !== 404) return response.status;
      await new Promise(resolve => setTimeout(resolve, 2000));
    }
  }, path);
  assert.deepEqual(size, [48, 24]);
  console.log('Worker PNG decoded at 48x24');
}

async function resume(page) {
  const sample = Buffer.alloc(16 * 1024 * 1024 + 23);
  for (let i = 0; i < sample.length; i++) sample[i] = i % 251;
  const sha256 = digest(sample);
  const created = await page.evaluate(async ({fileSize, sha256}) => {
    const response = await fetch('/api/file/uploads', {
      method:'POST', headers:{'X-Nexus-CSRF':'1', 'Content-Type':'application/json'},
      body:JSON.stringify({originalFileName:crypto.randomUUID() + '.bin', fileSize, sha256,
        metadata:{requestId:crypto.randomUUID()}}),
    });
    return {status:response.status, value:response.ok && await response.json()};
  }, {fileSize:sample.length, sha256});
  assert.equal(created.status, 200);
  const {partSize, uploadId, receivedParts} = created.value;
  assert.deepEqual(receivedParts, []);
  assert.equal(partSize, 8 * 1024 * 1024);
  const path = '/api/file/uploads/' + uploadId;
  const sent = [];
  page.on('request', request => {
    const target = new URL(request.url()).pathname;
    if (request.method() === 'PUT' && target.startsWith(path + '/parts/')) {
      sent.push(Number(target.split('/').at(-1)));
    }
  });
  const send = async number => {
    const status = await page.evaluate(async ({path, number, partSize, length}) => {
      const offset = (number - 1) * partSize;
      const body = new Uint8Array(Math.min(partSize, length - offset));
      for (let i = 0; i < body.length; i++) body[i] = (offset + i) % 251;
      const result = await fetch(path + '/parts/' + number, {method:'PUT', body,
        headers:{'X-Nexus-CSRF':'1', 'Content-Type':'application/octet-stream'}});
      return result.status;
    }, {path, number, partSize, length:sample.length});
    assert.equal(status, 204);
  };
  await send(1);
  await send(3);
  // Lose the tab's upload state. Only the session ID and original sample are needed to resume.
  await page.reload();
  const progress = await api(page, path);
  assert.equal(progress.status, 'Uploading');
  assert.equal(progress.partSize, partSize);
  assert.deepEqual(progress.receivedParts, [{start:1,end:1}, {start:3,end:3}]);
  for (let number = 1; number <= Math.ceil(sample.length / partSize); number++) {
    if (!progress.receivedParts.some(r => r.start <= number && number <= r.end)) await send(number);
  }
  assert.deepEqual(sent, [1, 3, 2]);
  const ready = await api(page, path);
  assert.equal(ready.status, 'Uploaded');
  assert.deepEqual(ready.receivedParts, [{start:1,end:3}]);
  const complete = async () => {
    const result = await page.evaluate(async path => {
      const response = await fetch(path + '/complete', {method:'POST', headers:{'X-Nexus-CSRF':'1'}});
      return {status:response.status, value:response.ok && await response.json()};
    }, path);
    assert.equal(result.status, 200);
    return result.value;
  };
  const item = await complete();
  assert.deepEqual(await complete(), item);
  assert.equal(item.size, sample.length);
  console.log('Uploaded 1 and 3, resumed only 2, both completions identical');
  await download(page, files + '/' + item.fileId + '/download',
    {...item, digest:sha256, etag:'"' + item.versionId + '"'});
  return item;
}

async function scenario(config, context, issuer, iam, file) {
  const admin = await login(context, issuer, iam, config.current, config.initial);
  const page = await switchApp(admin, file);
  if (config.private) {
    const baseline = await seed(page);
    await verifyRanges(page, baseline);
    await api(admin, '/api/iam/users', 'POST', {userName:'invited', name:'Invited', password:config.reader});
    await api(admin, '/api/iam/roles', 'POST', {name:'Transfer', permissions:['IAM.Access','File.Access','File.Workbench']});
    const users = await api(admin, '/api/iam/users?userName=invited');
    assert.equal(users.items.length, 1);
    baseline.roles = '/api/iam/users/' + users.items[0].id + '/roles';
    await api(admin, baseline.roles, 'PUT', {roles:['Transfer']});
    fs.writeFileSync(config.state, JSON.stringify(baseline), {flag:'wx', mode:0o600});
    await change(admin, withHomes(await registrations(admin), homes(false).slice(1)));
    return;
  }
  await ready(page);
  const baseline = JSON.parse(fs.readFileSync(config.state, 'utf8'));
  await verifyRanges(page, baseline);
  await denials(config, admin, page, issuer, iam, file, baseline);
  const image = await ordinary(page);
  assert(image.size > 1024 * 1024);
  await download(page, files + '/' + image.fileId + '/download', image);
  await singleVersion(page, image);
  await thumbnail(page, image);
  const resumed = await resume(page);
  await singleVersion(page, resumed);
  const listing = await api(page, files);
  assert.equal(listing.total, 3);
  assert.deepEqual(listing.items.map(v => v.versionId).sort(),
    [baseline.current.versionId, image.versionId, resumed.versionId].sort());
  console.log('Three files with exactly 2, 1, 1 versions');
}

if (require.main === module) {
  const config = JSON.parse(fs.readFileSync(0, 'utf8'));
  browser(config, (...args) => scenario(config, ...args)).catch(error => {
    const status = Number.isInteger(error.actual) ? error.actual : '';
    console.error(error.name, status, error.stack.split('\n').filter(l => /domain_(file|sso)[.]cjs:/.test(l)).join(' '));
    process.exitCode = 1;
  });
}

module.exports = {seed, verify, upload};
