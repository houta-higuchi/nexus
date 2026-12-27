const assert = require('node:assert/strict');
const { test } = require('node:test');
const { assertNewAudit } = require('./domain_sso.cjs');

for (const action of ['ApplicationUpdated', 'ClientUpdated', 'UserRolesChanged', 'AccessDenied']) {
  test(action + ' requires a new matching audit event', () => {
    const denied = action === 'AccessDenied';
    const expected = { action, target: denied ? 'reader' : 'admin', application: denied ? 'File' : 'IAM',
      result: denied ? '拒绝' : '成功', actorId: denied ? 'reader-id' : 'admin-id' };
    const previous = [{ id:'previous', ...expected }];
    const current = { id:'current', ...expected };
    assertNewAudit(previous, [...previous, current], expected);
    for (const changed of [{id:'previous'}, {id:''}, {action:'Logout'}, {target:'other'},
                           {application:'other'}, {result:'失败'}, {actorId:'other-id'}]) {
      assert.throws(() => assertNewAudit(previous, [...previous, {...current, ...changed}], expected), assert.AssertionError);
    }
  });
}
