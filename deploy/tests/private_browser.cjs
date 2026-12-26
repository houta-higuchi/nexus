// Explicit integration check. Only against a freshly delivered private environment.
// Credentials and vetted SPKI pins arrive on stdin and never appear in output.
const { createRequire } = require('node:module');
const { resolve } = require('node:path');
const { readFileSync } = require('node:fs');
const { chromium } = createRequire(resolve(process.argv[2], 'apps/iam-admin/package.json'))('playwright-core');
const { user, initial, current, pins } = JSON.parse(readFileSync(0, 'utf8'));
const iam = 'https://iam.localhost:18443/';
const file = 'https://file.localhost:18443/';
let stage = 'launch';
let browser;
async function main() {
  if (!user || !current || pins.length !== 3) throw Error();
  browser = await chromium.launch({ channel: 'chrome', headless: true, args: [
    '--ignore-certificate-errors-spki-list=' + pins.join(','),
    '--disable-background-networking', '--no-proxy-server'
  ] });
  const context = await browser.newContext();
  const page = await context.newPage();
  page.setDefaultTimeout(60000);
  page.on('response', r => {
    if (r.status() >= 400) {
      const url = new URL(r.url());
      console.log('http', stage, url.hostname.split('.')[0], url.pathname.split('/')[1].slice(0, 15), r.status());
    }
  });
  stage = 'login';
  await page.goto(iam);
  await page.locator('#username').waitFor();
  if (new URL(page.url()).origin !== 'https://sso.localhost:18443') throw Error();
  await page.locator('#username').fill(user);
  await page.locator('#password').fill(initial || current);
  await page.locator('#password').press('Enter');
  if (initial) {
    stage = 'first-password';
    await page.locator('#new-password').fill(current);
    await page.locator('#new-password').press('Enter');
  }
  stage = 'iam';
  await page.waitForURL(iam + '**');
  const state = await page.evaluate(async () => {
    const bff = await fetch('/bff/user');
    const api = await fetch('/api/iam/users');
    return [bff.status, api.status];
  });
  console.log('iam', ...state);
  if (state.some(status => status !== 200)) throw Error();
  stage = 'file-sso';
  const second = await context.newPage();
  second.setDefaultTimeout(60000);
  second.on('response', r => {
    const url = new URL(r.url());
    if (r.status() >= 400 || url.pathname.startsWith('/bff/')) console.log('file-response', url.pathname.slice(0, 30), r.status());
  });
  await Promise.all([
    second.waitForResponse(r => r.url() === file + 'bff/user' && r.status() === 200),
    second.goto(file),
  ]);
  const authorized = await second.evaluate(async () => (await fetch('/bff/user')).status);
  if (authorized !== 200) throw Error();
  console.log('file-sso ok');
  stage = 'file-transfer';
  const result = await second.evaluate(async () => {
    const headers = {'X-Nexus-CSRF':'1'};
    const sample = 'Nexus Cloud Dev ' + crypto.randomUUID();
    const form = new FormData();
    form.append('metadata', JSON.stringify({ requestId: crypto.randomUUID(), tags: [] }));
    form.append('file', new File([sample], 'nexus-check-' + crypto.randomUUID() + '.txt', {type:'text/plain'}));
    const uploaded = await fetch('/api/file/files', {method:'POST', headers, body:form});
    if (!uploaded.ok) return {upload:uploaded.status};
    const value = await uploaded.json();
    const base = '/api/file/files/' + value.fileId;
    const full = await fetch(base + '/download');
    const range = await fetch(base + '/download', {headers:{Range:'bytes=0-4'}});
    const info = await (await fetch(base)).json();
    const history = await fetch(base + '/versions/' + info.versionId + '/download');
    return {upload:uploaded.status, download:full.status, same:await full.text() === sample,
            range:range.status, part:await range.text() === 'Nexus', history:await history.text() === sample};
  });
  console.log('file', JSON.stringify(result));
  if (!(result.same && result.range === 206 && result.part && result.history)) throw Error();
  stage = 'resume';
  const resumed = await second.evaluate(async () => {
    const headers = {'X-Nexus-CSRF':'1'};
    const bytes = new Uint8Array(8 * 1024 * 1024 + 23);
    for (let i = 0; i < bytes.length; i++) bytes[i] = i % 251;
    const response = await fetch('/api/file/uploads', {
      method:'POST', headers:{...headers, 'Content-Type':'application/json'},
      body:JSON.stringify({originalFileName: 'resume-' + crypto.randomUUID() + '.bin',
        fileSize:bytes.length, metadata:{requestId:crypto.randomUUID(),tags:[]}})
    });
    if (!response.ok) return {create:response.status};
    const session = await response.json();
    const url = '/api/file/uploads/' + session.uploadId;
    const send = (index, body) => fetch(url + '/parts/' + index, {
      method:'PUT', headers:{...headers, 'Content-Type':'application/octet-stream'}, body
    });
    const one = await send(1, bytes.slice(0,session.partSize));
    if (!one.ok) return {first:one.status};
    const state = await (await fetch(url)).json();
    if (state.receivedParts[0]?.end !== 1) return {received:false};
    const two = await send(2, bytes.slice(session.partSize));
    if (!two.ok) return {second:two.status};
    const complete = () => fetch(url + '/complete',{method:'POST',headers});
    const item = await (await complete()).json();
    if (!item.fileId) return {completed:false};
    const again = await (await complete()).json();
    const result = await fetch('/api/file/files/' + item.fileId + '/download');
    const downloaded = new Uint8Array(await result.arrayBuffer());
    return {oneVersion:item.fileId === again.fileId && item.version === again.version,
            equal:downloaded.length === bytes.length && downloaded.every((v,i) => v === bytes[i])};
  });
  console.log('resume', JSON.stringify(resumed));
  if (!(resumed.oneVersion && resumed.equal)) throw Error();
  stage = 'worker';
  const thumb = await second.evaluate(async () => {
    const canvas = document.createElement('canvas');
    canvas.width = 384;
    canvas.height = 192;
    const ctx = canvas.getContext('2d');
    ctx.fillStyle = 'teal';
    ctx.fillRect(0, 0, 384, 192);
    const form = new FormData();
    const png = await new Promise(resolve => canvas.toBlob(resolve, 'image/png'));
    form.append('metadata', JSON.stringify({requestId:crypto.randomUUID(), tags:[]}));
    form.append('file', png, 'thumbnail-' + crypto.randomUUID() + '.png');
    const r = await fetch('/api/file/files', {method:'POST', headers:{'X-Nexus-CSRF':'1'}, body:form});
    if (!r.ok) return {upload:r.status};
    const record = await r.json();
    const base = '/api/file/files/' + record.fileId;
    const info = await (await fetch(base)).json();
    for (let i=0;i<25;i++) {
      await new Promise(resolve=>setTimeout(resolve, 1200));
      const t = await fetch(base + '/versions/' + info.versionId + '/thumbnail?size=small');
      if (t.status === 200) {
        const bitmap = await createImageBitmap(await t.blob());
        return {width:bitmap.width, height:bitmap.height};
      }
    }
    return {ready:false};
  });
  console.log('worker', JSON.stringify(thumb));
  if (!(thumb.width === 48 && thumb.height === 24)) throw Error();
  stage = 'logout';
  await second.evaluate(async () => {
    const response = await fetch('/bff/logout', {method:'POST',headers:{'X-Nexus-CSRF':'1'}});
    if (!response.ok) throw Error();
  });
  for (const tab of [page, second]) {
    const code = await tab.evaluate(async () => (await fetch('/bff/user')).status);
    console.log('after-logout', code);
    if (code !== 401) throw Error();
  }
}
main().catch(error => {
  console.error('failed', stage, error.name);
  process.exitCode = 1;
}).finally(async () => { if (browser) await browser.close(); });
