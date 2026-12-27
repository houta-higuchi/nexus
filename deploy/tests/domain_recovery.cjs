// Fresh browsers check the original identity and the exact two File versions on both sides.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const { browser, waitForAdmin, login, switchApp, identity, registrations, change, withHomes, homes, logout } = require('./domain_sso.cjs');
const { seed, verify, upload } = require('./domain_file.cjs');

async function check(config, context, issuer, iam, file) {
  const page = await login(context, issuer, iam, config.current, config.initial);
  const second = await switchApp(page, file);
  const account = await identity(page, second);
  const current = await registrations(page);
  assert.deepEqual(current.map(item => item.app.home), [iam, file]);
  if (config.stage === 'prepare' || config.stage === 'baseline') {
    const files = await seed(second, 'existing recovery sample', 'newer recovery sample');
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
      if (command === 'restore') await waitForAdmin(page);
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
