<script setup lang="ts">
import type { RuleRow } from '#/api/file/archives';
import type { TagItem } from '#/api/file/tags';
import { computed, ref } from 'vue';
import { Alert, Button, Popconfirm, Tag } from 'ant-design-vue';
import { resolvePath } from '#/api/file';
import { deleteRule, listRules, saveRule } from '#/api/file/archives';
import { tagOptions } from '#/api/file/tags';
import ManagementPage from '#/components/file/ManagementPage.vue';
import { useForm, useModal } from '#/hooks';
import { useFileGrid } from '#/hooks/file-grid';
import { columns, ruleForm, ruleModal } from './config';

const { Grid, read, busy, error, act, refresh } = useFileGrid(columns, listRules);
const options = ref<TagItem[]>([]);
const problem = ref('');
const ready = ref(false);
type Values = Pick<RuleRow, 'name' | 'tagIds' | 'rootPath' | 'isEnabled'>;
const [RuleForm, ruleFormApi] = useForm<Values>(computed(() => ruleForm(options.value)));
const [RuleModal, ruleModalApi] = useModal<RuleRow>(ruleModal, {
  async onOpened(scope) {
    try {
      await ruleFormApi.resetForm();
      if (!scope.isCurrent()) return;
      const tags = await tagOptions();
      if (!scope.isCurrent()) return;
      options.value = tags;
      const row = scope.getData();
      if (row) await ruleFormApi.setValues({ name: row.name, rootPath: row.rootPath, tagIds: [...row.tagIds], isEnabled: row.isEnabled });
      if (scope.isCurrent()) ready.value = true;
    } catch (e) {
      if (scope.isCurrent()) problem.value = (e as Error).message;
      throw e;
    }
  },
  async onConfirm(scope) {
    const values = await ruleFormApi.validateAndGetValues();
    if (!scope.isCurrent() || !values) return;
    const row = scope.getData();
    try {
      const { name, tagIds, rootPath, isEnabled } = values;
      const rootDirectoryId = row?.rootPath === rootPath ? row.rootDirectoryId : (await resolvePath(rootPath)).at(-1)?.id;
      if (!scope.isCurrent()) return;
      if (!rootDirectoryId) throw new Error('请指定已有的根目录。');
      await saveRule({ name, tagIds, rootDirectoryId, isEnabled }, row);
    } catch (e) {
      if (scope.isCurrent()) problem.value = (e as Error).message;
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    await refresh(!row);
  },
});

function edit(row?: RuleRow) {
  ready.value = false;
  problem.value = '';
  ruleModalApi.setState({ title: row ? '编辑规则' : ruleModal.title });
  ruleModalApi.open(row);
}
</script>

<template>
  <ManagementPage title="目录配置" description="按一级标签的选择顺序生成路径。停用保留已有归档，重新启用将重算历史文件。"
    :error="error" :busy="busy" @read="read">
    <template #actions><Button type="primary" :disabled="busy" @click="edit()">新增规则</Button></template>
    <Grid>
      <template #status="{ row }"><Tag :color="row.isEnabled ? 'success' : 'default'">{{ row.isEnabled ? '已启用' : '已停用' }}</Tag></template>
      <template #actions="{ row }">
        <Button type="link" :disabled="busy" @click="edit(row)">编辑</Button>
        <Button type="link" :disabled="busy" @click="act(() => saveRule({ ...row, isEnabled: !row.isEnabled }, row))">
          {{ row.isEnabled ? '停用' : '启用' }}
        </Button>
        <Popconfirm title="删除后将异步清理此规则的归档来源，确定删除？" ok-text="确认删除" @confirm="act(() => deleteRule(row))">
          <Button type="link" danger :disabled="busy">删除</Button>
        </Popconfirm>
      </template>
    </Grid>
    <RuleModal>
      <RuleForm v-show="ready" />
      <Alert v-if="problem" type="error" :message="problem" />
      <Button v-if="problem && !ready" @click="edit(ruleModalApi.getData())">重试读取</Button>
    </RuleModal>
  </ManagementPage>
</template>
