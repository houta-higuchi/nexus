import assert from 'node:assert/strict';
import { test } from 'node:test';

import { openPage } from './browser.mjs';

async function openForm(t, query = '') {
  const page = await openPage(t);
  await page.goto('/tests/form.html' + query);
  await page.getByRole('region', { name: '资料' }).getByRole('textbox').waitFor();
  return page;
}

test('默认表单没有操作按钮，读取输入和开关值，局部回填保留其他输入', async (t) => {
  const page = await openForm(t);
  const profile = page.getByRole('region', { name: '资料' });
  const name = profile.getByRole('textbox');
  assert.equal(await name.inputValue(), '小王');
  assert.equal(await profile.getByRole('button').count(), 0);
  await name.fill('小李');
  await profile.getByRole('switch').click();
  assert.deepEqual(await page.evaluate(() => window.profileApi.getValues()), {
    active: true,
    name: '小李',
  });
  await page.evaluate(() => window.profileApi.setValues({ name: '小吴' }));
  assert.equal(await name.inputValue(), '小吴');
  assert.equal(await profile.getByRole('switch').isChecked(), true);
});

test('读取草稿不校验，纯校验显示错误或返回数据，均不提交', async (t) => {
  const page = await openForm(t);
  const name = page.getByRole('region', { name: '资料' }).getByRole('textbox');
  const error = page.getByText('请填写完整姓名');
  await page.evaluate(() => window.profileApi.setValues({ name: '李' }));
  const draft = await page.evaluate(() => window.profileApi.getValues());
  assert.equal(draft.name, '李');
  assert.equal(await error.count(), 0);
  const validate = () =>
    page.evaluate(() => window.profileApi.validateAndGetValues());
  assert.equal(await validate(), undefined);
  await error.waitFor();
  await name.fill('李华');
  assert.deepEqual(await validate(), { active: false, name: '李华' });
  await name.press('Enter');
  assert.deepEqual(await page.evaluate(() => window.submissions), []);
});

test('程序重置清除错误并恢复初值，其他表单输入不受影响，用户重置仅在恢复后通知一次', async (t) => {
  const page = await openForm(t);
  const profile = page.getByRole('region', { name: '资料' }).getByRole('textbox');
  const keyword = page.getByRole('region', { name: '查询' }).getByRole('textbox');
  await profile.fill('小周');
  await keyword.fill('王');
  await page.getByRole('button', { name: '查询用户' }).click();
  const error = page.getByText('关键词过短');
  await error.waitFor();
  await page.evaluate(() => window.searchApi.resetForm());
  await error.waitFor({ state: 'hidden' });
  assert.equal(await keyword.inputValue(), '初值');
  assert.deepEqual(await page.evaluate(() => window.searches), []);
  await keyword.fill('王五');
  await page.getByRole('button', { name: '重置查询' }).click();
  await page.waitForFunction(() => window.searches.length > 0);
  assert.deepEqual(await page.evaluate(() => window.searches), ['重置初值']);
  assert.equal(await profile.inputValue(), '小周');
});

test('查询按钮与回车每次仅提交一次通过校验的内容', async (t) => {
  const page = await openForm(t);
  const keyword = page.getByRole('region', { name: '查询' }).getByRole('textbox');
  await keyword.fill('张三');
  await page.getByRole('button', { name: '查询用户' }).click();
  await page.waitForFunction(() => window.searches.length > 0);
  await keyword.fill('李四');
  await keyword.press('Enter');
  await page.waitForFunction(() => window.searches.length > 1);
  assert.deepEqual(await page.evaluate(() => window.searches), ['查询张三', '查询李四']);
});

test('响应式字段和联动保留已有输入，可选择查询得到的选项', async (t) => {
  const page = await openForm(t);
  const profile = page.getByRole('region', { name: '资料' });
  const toggle = page.getByRole('button', { name: '切换详情' });
  const department = profile.getByRole('combobox');
  const name = profile.getByRole('textbox');
  await name.fill('小林');
  await toggle.click();
  assert.equal(await department.count(), 0);
  await profile.getByRole('switch').click();
  await department.click();
  await page.getByText('销售部', { exact: true }).click();
  const values = await page.evaluate(() => window.profileApi.getValues());
  assert.deepEqual(values, { name: '小林', active: true, department: 'sales' });
  await toggle.click();
  await department.waitFor({ state: 'detached' });
  assert.equal(await name.inputValue(), '小林');
});

test('通过局部配置更新标签后，保留当前输入', async (t) => {
  const page = await openForm(t);
  const profile = page.getByRole('region', { name: '资料' });
  const name = profile.getByRole('textbox');
  await name.fill('小马');
  await page.evaluate(() =>
    window.profileApi.updateSchema([{ fieldName: 'name', label: '姓名全称' }]),
  );
  await profile.getByText('姓名全称').waitFor();
  assert.equal(await name.inputValue(), '小马');
});

test('异步校验期间修改输入时，不返回未经校验的新值', async (t) => {
  const page = await openForm(t);
  const name = page.getByRole('region', { name: '资料' }).getByRole('textbox');
  await page.evaluate(() => {
    const gate = Promise.withResolvers();
    window.delayNameCheck(() => {
      window.release = gate.resolve;
      return gate.promise;
    });
    window.pending = window.profileApi.validateAndGetValues();
  });
  await page.waitForFunction(() => !!window.release);
  await name.fill('王');
  const result = await page.evaluate(() => {
    window.release(true);
    return window.pending;
  });
  assert.equal(result, undefined);
  assert.equal(await name.inputValue(), '王');
  await name.fill('王五');
  assert.deepEqual(await page.evaluate(() => window.profileApi.validateAndGetValues()), {
    active: false,
    name: '王五',
  });
});

test('自动查询时程序重置不通知，点击重置只通知一次，后续修改仍能自动查询', async (t) => {
  const page = await openForm(t, '?auto');
  const keyword = page.getByRole('region', { name: '查询' }).getByRole('textbox');
  await page.clock.install();
  await keyword.fill('王五');
  await page.waitForFunction(() => window.searches.includes('查询王五'));
  await page.evaluate(() => window.searchApi.resetForm());
  await page.clock.fastForward(1000);
  assert.deepEqual(await page.evaluate(() => window.searches), ['查询王五']);

  await keyword.fill('李四');
  await page.waitForFunction(() => window.searches.includes('查询李四'));
  await page.getByRole('button', { name: '重置查询' }).click();
  await page.waitForFunction(() => window.searches.includes('重置初值'));
  await page.clock.fastForward(1000);
  await keyword.fill('张三');
  await page.waitForFunction(() => window.searches.includes('查询张三'));
  assert.deepEqual(await page.evaluate(() => window.searches), [
    '查询王五', '查询李四', '重置初值', '查询张三',
  ]);
});
