// The disposable Firefox profile already trusts only the test CA for these sites.
const { strict: assert } = require('node:assert');
const { resolve } = require('node:path');
const build = process.env.NEXUS_SITE_BUILD_ROOT || resolve(__dirname, '../..');
const { firefox } = require('node:module').createRequire(resolve(build, 'apps/iam-admin/package.json'))('playwright-core');

// Keep the URL, Host and SNI at the default port when another suite owns local 443.
async function run() {
  let relay;
  if (process.argv[3]) {
    const port = Number(process.argv[3]);
    assert(Number.isInteger(port) && port > 0 && port < 65536);
    relay = require('node:http').createServer();
    relay.on('connect', (request, client, head) => {
      if (!/^(?:(?:sso|iam|file)\.)?nekopang\.site:443$/.test(request.url)) {
        client.destroy();
        return;
      }
      const upstream = require('node:net').connect(port, '127.0.0.1', () => {
        client.write('HTTP/1.1 200 Connection established\r\n\r\n');
        upstream.write(head);
        client.pipe(upstream).pipe(client);
      });
      client.on('error', () => upstream.destroy());
      upstream.on('error', () => client.destroy());
    });
    await new Promise(resolve => relay.listen(0, '127.0.0.1', resolve));
    relay.unref();
  }
  const browser = await firefox.launchPersistentContext(process.argv[2], {
    headless: true,
    firefoxUserPrefs: {
      'network.dns.localDomains': 'nekopang.site,sso.nekopang.site,iam.nekopang.site,file.nekopang.site',
      'network.dns.disableIPv6': true,
      'network.proxy.type': relay ? 1 : 0,
      'network.proxy.ssl': '127.0.0.1',
      'network.proxy.ssl_port': relay ? relay.address().port : 0,
    },
  });
  try {
    console.log('Firefox', browser.browser().version());
    const page = await browser.newPage();
    for (const [site, target] of [['', 'auth-server'], ['sso.', 'auth-server'],
                                 ['iam.', 'iam-gateway'], ['file.', 'file-gateway']]) {
      const response = await page.goto('https://' + site + 'nekopang.site/' + (site ? '' : '?next=other'));
      assert.equal(response.status(), 200);
      assert.equal(page.url(), 'https://' + (site || 'sso.') + 'nekopang.site/');
      assert.equal(await page.locator('body').innerText(), target);
    }
  } finally {
    await browser.close();
    relay?.close();
  }
}
run().catch(error => { console.error(error); process.exitCode = 1; });
