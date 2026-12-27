// Explicit integration test against a disposable environment. Never log request bodies or URLs.
const assert = require('node:assert/strict');
const { createRequire } = require('node:module');
const { resolve } = require('node:path');
const build = process.env.NEXUS_SITE_BUILD_ROOT || resolve(__dirname, '../..');
const { firefox } = createRequire(resolve(build, 'apps/iam-admin/package.json'))('playwright-core');

async function discovery(page, issuer) {
  const response = await page.goto(issuer + '.well-known/openid-configuration');
  assert.equal(response.status(), 200);
  const metadata = await response.json();
  assert.equal(metadata.issuer, issuer);
  assert.equal(metadata.authorization_endpoint, issuer + 'connect/authorize');
  assert.equal(metadata.token_endpoint, issuer + 'connect/token');
}

const http = require('node:http');
const net = require('node:net');
const https = require('node:https');
const fs = require('node:fs');

function homes(privateMode) {
  const suffix = privateMode ? '.localhost:18443/' : '.nekopang.site/';
  return ['sso', 'iam', 'file'].map(site => 'https://' + site + suffix);
}

// Preserve the external port, SNI, hostname verification and Host while using a random loopback port.
async function browser(config, run) {
  const origins = homes(config.private);
  const allowed = origins.map(url => new URL(url).hostname + (config.private ? ':18443' : ':443'));
  const proxy = http.createServer((_, response) => response.writeHead(403).end());
  proxy.on('connect', (request, client, head) => {
    if (!allowed.includes(request.url)) return client.destroy();
    const upstream = net.connect(config.port, '127.0.0.1', () => {
      client.write('HTTP/1.1 200 Connection Established\r\n\r\n');
      if (head.length) upstream.write(head);
      client.pipe(upstream).pipe(client);
    });
    client.on('error', () => upstream.destroy());
    upstream.on('error', () => client.destroy());
    client.on('close', () => upstream.destroy());
  });
  await new Promise(resolve => proxy.listen(0, '127.0.0.1', resolve));
  let context;
  try {
    context = await firefox.launchPersistentContext(process.argv[2], {
      headless: true, timeout: 900000,
      firefoxUserPrefs: {
        'network.proxy.type': 1,
        'network.proxy.ssl': '127.0.0.1',
        'network.proxy.ssl_port': proxy.address().port,
        'network.proxy.no_proxies_on': '',
        'network.proxy.allow_hijacking_localhost': true,
        'network.dns.disablePrefetch': true,
        'network.dns.localDomains': origins.map(url => new URL(url).hostname).join(','),
        'network.dns.disableIPv6': true,
      },
    });
    context.setDefaultTimeout(180000);
    context.on('response', r => {
      const url = new URL(r.url());
      if (r.status() >= 400) console.log(url.hostname.split('.')[0], url.pathname.split('/')[1], r.status());
    });
    console.log('Firefox', context.browser().version(), config.stage);
    await run(context, ...origins);
  } finally {
    if (context) await context.close();
    proxy.close();
  }
}

// Reuse DeliveryTests' complete deep link, including both query and fragment.
async function login(context, issuer, iam, password, initial, user = 'admin') {
  const page = context.pages()[0] || await context.newPage();
  const target = iam + '#/workspace?view=recent#activity';
  await page.goto(target);
  await page.locator('#username').waitFor();
  assert.equal(new URL(page.url()).origin, new URL(issuer).origin);
  const icon = page.getByAltText('应用图标');
  assert(await icon.evaluate(async image => { await image.decode(); return image.naturalWidth > 0; }));
  await page.locator('#username').fill(user);
  await page.locator('#password').fill(initial || password);
  await page.locator('#password').press('Enter');
  if (initial) {
    await page.locator('#new-password').fill(password);
    await page.locator('#new-password').press('Enter');
  }
  await page.waitForURL(target);
  await page.getByRole('button', { name: '切换应用' }).waitFor();
  console.log('IAM deep link restored');
  // On a cold VM, IAM route discovery can exceed the gateway's 10s deadline.
  // Probe only this read-only query before starting the administrator checks.
  if (user === 'admin') {
    for (let attempt = 1; ; attempt++) {
      const status = await page.evaluate(async () => (await fetch('/api/iam/users?userName=admin')).status);
      if (status === 200) break;
      assert.equal(status, 503);
      assert(attempt < 5, 'IAM administration unavailable');
      console.log('Waiting for IAM administration');
      await new Promise(resolve => setTimeout(resolve, 1500));
    }
  }
  return page;
}

async function api(page, path, method = 'GET', body, expected = method === 'GET' ? 200 : 204, csrf = true) {
  const response = await page.evaluate(async ({path, method, body, csrf}) => {
    const headers = {};
    if (method !== 'GET' && csrf) headers['X-Nexus-CSRF'] = '1';
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const result = await fetch(path, {method, headers, body: JSON.stringify(body), redirect:'manual'});
    return { status: result.status, data: result.status === 200 && method === 'GET' ? await result.json() : null };
  }, {path, method, body, csrf});
  assert.equal(response.status, expected);
  return response.data;
}

async function switchApp(page, file) {
  const second = await page.context().newPage();
  await page.getByRole('button', { name: '切换应用' }).click();
  const link = page.getByRole('navigation', { name: '应用列表' }).getByText('File', {exact:true});
  const href = await link.getAttribute('href');
  assert.equal(href, file);
  await second.goto(href);
  await second.getByRole('heading', { name: '文件资源管理器' }).waitFor();
  const profile = await api(second, '/bff/user');
  assert(profile.permissions.includes('File.Workbench'));
  await api(second, '/bff/user/workbench');
  console.log('File SSO and workbench authorized');
  return second;
}

const users = '/api/iam/users';
const applications = '/api/iam/applications';
const clients = '/api/iam/clients';

async function user(page, name) {
  const { items } = await api(page, users + '?userName=' + name);
  assert.equal(items.length, 1);
  assert.equal(items[0].userName, name);
  return items[0];
}

async function identity(page, second) {
  const { id, roles } = await user(page, 'admin');
  assert.deepEqual(roles, ['系统管理员']);
  const iam = (await api(page, '/bff/user')).permissions.sort();
  const file = (await api(second, '/bff/user')).permissions.sort();
  assert(iam.includes('IAM.Users'));
  assert(file.includes('File.Access'));
  return { id, roles, iam, file };
}

async function registrations(page) {
  const apps = await api(page, applications + '?page=1');
  const web = await api(page, clients + '?page=1');
  assert.equal(apps.length, 2);
  assert.equal(web.length, 2);
  return ['IAM', 'File'].map(code => {
    const app = apps.find(item => item.code === code);
    const client = web.find(item => item.clientId === code.toLowerCase() + '-web');
    assert.equal(client.application, code);
    assert.equal(client.scope, 'openid offline_access');
    assert.equal(client.callback, app.home + 'bff/callback');
    assert.equal(client.logout, app.home);
    assert(app.enabled && client.enabled);
    return { app, client };
  });
}

function withHomes(current, destinations) {
  return current.map(({app, client}, index) => {
    const home = destinations[index];
    return { app: {...app, home}, client: {...client, callback: home + 'bff/callback', logout: home} };
  });
}

async function baselineUser(page, password) {
  // Dedicated IAM-only subject for the denial and revocation case. No change to the original user.
  await api(page, users, 'POST', {userName:'reader', name:'Reader', password});
  await api(page, '/api/iam/roles', 'POST', {name:'Reader', permissions:['IAM.Access']});
  const { id } = await user(page, 'reader');
  await api(page, users + '/' + id + '/roles', 'PUT', {roles:['Reader']});
}

const auditPath = '/api/iam/audit';

function assertNewAudit(before, after, expected) {
  const seen = new Set(before.map(event => event.id));
  const matches = after.filter(event => event.id && !seen.has(event.id) &&
    Object.entries(expected).every(([key, value]) => event[key] === value));
  assert(matches.length > 0, 'Missing new ' + expected.action + ' audit event');
}

// For these management events the public target is the operator name.
// Check the affected account or registration separately by reading it back.
async function auditedPut(page, path, body, action, application, actorId) {
  const before = await api(page, auditPath);
  await api(page, path, 'PUT', body);
  const after = await api(page, auditPath);
  assertNewAudit(before, after, {action, application, result:'成功', target:'admin', actorId});
  assert(!after.some(event => event.action === 'ClientSecretRotated'));
}

async function revoke(page, name) {
  const subject = await user(page, name);
  assert(subject.roles.length > 0);
  await auditedPut(page, users + '/' + subject.id + '/roles', {roles:[]},
    'UserRolesChanged', 'IAM', (await user(page, 'admin')).id);
  assert.deepEqual((await user(page, name)).roles, []);
}

async function change(page, target) {
  const actor = (await user(page, 'admin')).id;
  for (const {app, client} of target) {
    await auditedPut(page, applications + '/' + app.code, app, 'ApplicationUpdated', app.code, actor);
    assert.deepEqual((await api(page, applications)).find(a => a.code === app.code), app);
    await auditedPut(page, clients + '/' + client.clientId, client, 'ClientUpdated', app.code, actor);
    assert.deepEqual((await api(page, clients)).find(c => c.clientId === client.clientId), client);
  }
  assert.deepEqual(await registrations(page), target);
  assert(!(await api(page, auditPath)).some(event => event.action === 'ClientSecretRotated'));
  console.log('Both Home, callback and logout changes read back and audited');
}

async function tickets(context, iam, file) {
  const result = [];
  for (const [site, url] of [['iam', iam], ['file', file]]) {
    const cookies = await context.cookies(url);
    assert.equal(cookies.length, 1);
    const [cookie] = cookies;
    assert.equal(cookie.name, '__Host-Nexus.' + site + '-web');
    assert.equal(cookie.path, '/');
    assert.equal(cookie.domain, new URL(url).hostname);
    assert(cookie.secure && cookie.httpOnly && cookie.sameSite === 'Lax');
    result.push(cookie);
  }
  assert(result[0].value !== result[1].value);
  return result;
}

// Pin to the same loopback edge even when Firefox has just cleared its cookies.
async function sessions(config, cookies, expected, cross = false) {
  for (const [i, c] of cookies.entries()) {
    const host = c.domain + (config.private ? ':18443' : '');
    const status = await new Promise((resolve, reject) => {
      const req = https.get({
        hostname:'127.0.0.1', port:config.port, servername:c.domain, ca:config.ca, agent:false,
        path:'/bff/user', headers:{Host:host, Cookie:c.name + '=' + cookies[cross ? 1-i : i].value},
      }, res => { res.resume(); resolve(res.statusCode); });
      req.setTimeout(60000, () => req.destroy(new Error()));
      req.on('error', reject);
    });
    assert.equal(status, expected);
  }
}

async function logout(config, page, second, fromFile) {
  const origins = homes(config.private);
  const cookies = await tickets(page.context(), origins[1], origins[2]);
  await sessions(config, cookies, 200);
  await sessions(config, cookies, 401, true);
  await api(fromFile ? second : page, '/bff/logout', 'POST', undefined, 200);
  for (const tab of [page, second]) await api(tab, '/bff/user', 'GET', undefined, 401);
  await sessions(config, cookies, 401);
  console.log(fromFile ? 'File' : 'IAM', 'logout: browser and both old sessions 401');
}

async function denials(config, page, current, issuer, iam, file) {
  const tab = await page.context().newPage();
  // Empty 400 responses can abort a Firefox navigation. Observe status without following redirects.
  await api(page, '/bff/login?returnUrl=https://outside.invalid/', 'GET', undefined, 400);
  const params = new URLSearchParams({
    response_type:'code', scope:'openid offline_access', state:'state', nonce:'nonce',
    code_challenge_method:'S256', code_challenge:'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM',
    client_id:'iam-web', redirect_uri:homes(true)[1] + 'bff/callback',
  });
  await tab.goto(issuer);
  assert.equal(new URL(tab.url()).origin, new URL(issuer).origin);
  await api(tab, '/connect/authorize?' + params, 'GET', undefined, 400);
  await tab.close();
  const path = applications + '/File';
  const altered = {...current[1].app, name:'Unapproved'};
  await api(page, path, 'PUT', altered, 403, false);
  assert.deepEqual(await registrations(page), current);
  console.log('Old callback and external return 400, missing CSRF 403, registration unchanged');

  const reader = await page.context().browser().newContext();
  reader.setDefaultTimeout(180000);
  try {
    const limited = await login(reader, issuer, iam, config.reader, undefined, 'reader');
    const other = await reader.newPage();
    const before = await api(page, auditPath);
    const denied = await other.goto(file + 'bff/login');
    assert.equal(denied.status(), 403);
    assert.equal(new URL(other.url()).pathname, '/connect/authorize');
    assert(!(await reader.cookies(file)).some(c => c.name === '__Host-Nexus.file-web'));
    await api(limited, path, 'PUT', altered, 403);
    assert.deepEqual(await registrations(page), current);
    const subject = await user(page, 'reader');
    assert.deepEqual(subject.roles, ['Reader']);
    await api(limited, '/bff/user');
    assertNewAudit(before, await api(page, auditPath), {action:'AccessDenied', application:'File',
      result:'拒绝', target:'reader', actorId:subject.id});
    await revoke(page, 'reader');
    await api(limited, '/bff/user', 'GET', undefined, 403);
    console.log('File entry, unauthorized write and next request after revocation 403, AccessDenied audited');
  } finally {
    await reader.close();
  }
}

async function scenario(config, context, issuer, iam, file) {
  await discovery(context.pages()[0] || await context.newPage(), issuer);
  console.log('Issuer and protocol endpoints verified');
  const first = config.stage === 'prepare';
  const page = await login(context, issuer, iam, config.current, first && config.initial);
  const second = await switchApp(page, file);
  const account = await identity(page, second);
  const current = await registrations(page);
  assert.deepEqual(current.map(x => x.app.home), [iam, file]);
  if (first) {
    await baselineUser(page, config.reader);
    fs.writeFileSync(config.state, JSON.stringify({account, current}), {flag:'wx', mode:0o600});
    const target = withHomes(current, homes(false).slice(1));
    await change(page, target);
  } else {
    const baseline = JSON.parse(fs.readFileSync(config.state, 'utf8'));
    assert.deepEqual(account, baseline.account);
    assert.deepEqual(current, withHomes(baseline.current, [iam, file]));
    if (config.stage === 'iam') await denials(config, page, current, issuer, iam, file);
    await logout(config, page, second, config.stage === 'file');

  }
}

if (require.main === module) {
  const config = JSON.parse(fs.readFileSync(0, 'utf8'));
  browser(config, (...args) => scenario(config, ...args))
    .catch(error => { console.error(error.name, error.name === 'TypeError' && /^[A-Za-z ()'.,_]+$/.test(error.message) ? error.message : '', error.stack.split('\n').filter(l => l.includes('domain_sso.cjs:')).join(' ')); process.exitCode = 1; });
}

module.exports = { assertNewAudit, revoke, scenario, browser, homes, api, login, switchApp, identity, registrations, withHomes, change, logout };
