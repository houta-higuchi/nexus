// The disposable Firefox profile already trusts only the test CA for these sites.
const { strict: assert } = require('node:assert');
const { firefox } = require('../../apps/iam-admin/node_modules/playwright-core');

async function run() {
  const browser = await firefox.launchPersistentContext(process.argv[2], {
    headless: true,
    firefoxUserPrefs: {
      'network.dns.localDomains': 'nekopang.site,sso.nekopang.site,iam.nekopang.site,file.nekopang.site',
      'network.dns.disableIPv6': true,
      'network.proxy.type': 0,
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
  }
}
run().catch(error => { console.error(error); process.exitCode = 1; });
