import assert from 'node:assert/strict';
import { test } from 'node:test';
import { canOperate, menuPermissions } from '../src/utils/iam-operations.ts';

test('接管后的列表和写操作各自需要当前会话授予，其他菜单沿用原准入', () => {
  const old = ['IAM.Users', 'IAM.Roles', 'IAM.Applications', 'IAM.Clients', 'IAM.Audit'];
  assert.equal(canOperate(old, 'User.Create'), true);
  assert.ok(menuPermissions(old).includes('IAM.Role.List'));
  const active = [...old, 'IAM.Management.Active', 'IAM.User.Unlock', 'IAM.Role.List'];
  assert.equal(canOperate(active, 'User.Create'), false);
  assert.equal(canOperate(active, 'User.Unlock'), true);
  assert.equal(canOperate(active, 'User.AssignRoles'), false);
  const menus = menuPermissions(active);
  assert.ok(menus.includes('IAM.Role.List'));
  assert.ok(menus.includes('IAM.User.List'));
  assert.ok(menus.includes('IAM.Clients'));
  assert.ok(!menus.includes('IAM.Client.List'));
  assert.ok(!menus.includes('IAM.Audit.List'));
  assert.ok(!menuPermissions([...active, 'IAM.Profiles.Active']).includes('IAM.User.List'));
});
