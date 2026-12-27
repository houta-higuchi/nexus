// Fresh browsers check the original identity and the exact two File versions on both sides.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const { browser, api, login, switchApp, identity, registrations, change, withHomes, homes, logout } = require('./domain_sso.cjs');
const { createHash } = require('node:crypto');

// Only a two-version sample. The transfer suite covers resume, ranges and thumbnails.
async function upload(page, sample, fileId) {
  const { status, value } = await page.evaluate(async ({ sample, fileId }) => {
    const form = new FormData();
    const metadata = { requestId: crypto.randomUUID() };
    if (fileId) Object.assign(metadata, { fileId, baseVersion: 1 });
    form.append('metadata', JSON.stringify(metadata));
    form.append('file', new File([sample], crypto.randomUUID() + '.txt', {type:'text/plain'}));
    const response = await fetch('/api/file/files', {method:'POST', headers:{'X-Nexus-CSRF':'1'}, body:form});
    return {status:response.status, value:response.ok && await response.json()};
  }, { sample, fileId });
  assert.equal(status, 200);
  assert.equal(value.status, 'Completed');
  assert.equal(value.version, fileId ? 2 : 1);
  return { fileId:value.fileId, versionId:value.versionId, digest:createHash('sha256').update(sample).digest('hex') };
}

async function seed(page) {
  const first = await upload(page, 'existing recovery sample');
  const current = await upload(page, 'newer recovery sample', first.fileId);
  assert.equal(current.fileId, first.fileId);
  assert.notEqual(current.versionId, first.versionId);
  return { first, current };
}

async function verify(page, { first, current }) {
  const base = '/api/file/files/' + first.fileId;
  const versions = await api(page, base + '/versions');
  assert.equal(versions.total, 2);
  assert.deepEqual(versions.items.map(item => item.versionId), [current.versionId, first.versionId]);
  for (const [version, path] of [[first, '/versions/' + first.versionId], [current, '']]) {
    const { status, etag, data } = await page.evaluate(async path => {
      const response = await fetch(path, {cache:'no-store', redirect:'manual'});
      return {status:response.status, etag:response.headers.get('etag'), data:Array.from(new Uint8Array(await response.arrayBuffer()))};
    }, base + path + '/download');
    assert.equal(status, 200);
    assert.equal(etag, '"' + version.versionId + '"');
    assert.equal(createHash('sha256').update(Buffer.from(data)).digest('hex'), version.digest);
    console.log('Verified sample SHA-256', version.digest);
  }
}

async function check(config, context, issuer, iam, file) {
  const page = await login(context, issuer, iam, config.current, config.initial);
  const second = await switchApp(page, file);
  const account = await identity(page, second);
  const current = await registrations(page);
  assert.deepEqual(current.map(item => item.app.home), [iam, file]);
  if (config.stage === 'prepare' || config.stage === 'baseline') {
    const files = await seed(second);
    await verify(second, files);
    fs.writeFileSync(config.state, JSON.stringify({ account, current, files }), { flag:'wx', mode:0o600 });
  } else {
    const saved = JSON.parse(fs.readFileSync(config.state, 'utf8'));
    assert.deepEqual(account, saved.account);
    assert.deepEqual(current, withHomes(saved.current, [iam, file]));
    if (config.stage === 'write') {
      const fresh = await upload(second, 'independent post-check');
      assert.notEqual(fresh.fileId, saved.files.first.fileId);
      console.log('New sample accepted via user entrance');
    }
    await verify(second, saved.files);
  }
  await logout(config, page, second, false);
}

// Keep the operator signed in during maintenance. No cookies or passwords in files or command arguments.
async function operator(config, input, context, issuer, iam) {
  const page = await login(context, issuer, iam, config.current);
  const saved = JSON.parse(fs.readFileSync(config.state, 'utf8'));
  assert.deepEqual(await registrations(page), saved.current);
  // Leave the SPA before restarting hosts so no background navigation competes with restoration.
  await page.goto(iam + 'favicon.ico');
  assert.deepEqual(await registrations(page), saved.current);
  console.log('ready');
  for await (const command of input) {
    assert(['apply', 'restore'].includes(command));
    const target = command === 'restore' ? saved.current : withHomes(saved.current, homes(false).slice(1));
    try {
      if (command === 'restore') {
        // Wait for the restarted IAM route catalogue using only a read, as in the login fixture.
        for (let attempt = 1; ; attempt++) {
          const status = await page.evaluate(async () => (await fetch('/api/iam/users?userName=admin')).status);
          if (status === 200) break;
          assert.equal(status, 503);
          assert(attempt < 5, 'IAM administration unavailable');
        }
      }
      await change(page, target);
      console.log('ready');
    } catch (error) {
      report(error);
      console.log('failed');
    }
  }
}

function report(error) {
  console.error(error.name, error.stack.split('\n').filter(line => /domain_\w+\.cjs:\d+/.test(line)).join(' '));
}

async function run() {
  const lines = require('node:readline').createInterface({ input:process.stdin })[Symbol.asyncIterator]();
  const config = JSON.parse((await lines.next()).value);
  if (config.stage === 'operator') {
    return browser(config, (...args) => operator(config, lines, ...args));
  }
  return browser(config, (...args) => check(config, ...args));
}

run().catch(error => { report(error); process.exitCode = 1; });
