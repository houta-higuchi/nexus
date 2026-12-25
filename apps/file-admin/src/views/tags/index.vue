<script setup lang="ts">
import type { Conflict, TagItem } from '#/api/file/tags';
import { computed, ref } from 'vue';
import { Alert, Button, message, Popconfirm, Tag } from 'ant-design-vue';
import { FileError } from '#/api/file';
import { createValue, deleteTag, listTags, listValues, mergeTags, saveTag, tagOptions, toggleTag } from '#/api/file/tags';
import ManagementPage from '#/components/file/ManagementPage.vue';
import { useForm, useModal } from '#/hooks';
import { useFileGrid } from '#/hooks/file-grid';
import { children, columns, mergeForm, mergeModal, tagForm, tagModal, valueForm, valueModal } from './config';

const { Grid, read, busy, error, act, refresh } = useFileGrid(columns, listTags);
const editing = ref(false);
const ready = ref(false);
const [TagForm, tagFormApi] = useForm<Pick<TagItem, 'name' | 'type'>>(computed(() => tagForm(editing.value)));
const [TagModal, tagModalApi] = useModal<TagItem>(tagModal, {
  async onOpened(scope) {
    await tagFormApi.resetForm();
    const row = scope.getData();
    if (scope.isCurrent() && row) await tagFormApi.setValues({ name: row.name, type: row.type });
    if (scope.isCurrent()) ready.value = true;
  },
  async onConfirm(scope) {
    const input = await tagFormApi.validateAndGetValues();
    if (!input || !scope.isCurrent()) return;
    const row = scope.getData();
    try {
      await saveTag(input.name, input.type, row?.id);
    } catch (e) {
      if (scope.isCurrent()) message.error((e as Error).message);
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    await refresh(!row);
  },
});
function edit(row?: TagItem) {
  ready.value = false;
  editing.value = !!row;
  tagModalApi.setState({ title: row ? '编辑标签' : tagModal.title });
  tagModalApi.open(row);
}

const parent = ref<TagItem>();
const { Grid: ValueGrid, read: readValues, busy: valueBusy, error: valueError, act: changeValue, refresh: refreshValues }
  = useFileGrid(children, paging => listValues(parent.value!.id, paging));
const valueReady = ref(false);
const [ValueForm, valueFormApi] = useForm<{ value: string }>(valueForm);
const [ValueModal, valueModalApi] = useModal<TagItem>(valueModal, {
  async onOpened(scope) {
    await valueFormApi.resetForm();
    if (scope.isCurrent()) valueReady.value = true;
  },
  async onConfirm(scope) {
    const input = await valueFormApi.validateAndGetValues();
    if (!input || !scope.isCurrent()) return;
    try {
      await createValue(scope.getData()!.id, input.value);
    } catch (e) {
      if (scope.isCurrent()) message.error((e as Error).message);
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    await refreshValues(true);
  },
});

const targets = ref<TagItem[]>([]);
const conflicts = ref<Conflict[]>([]);
const problem = ref('');
const [MergeForm, mergeFormApi] = useForm<{ target: string }>(computed(() => mergeForm(targets.value)));
const [MergeModal, mergeModalApi] = useModal<TagItem>(mergeModal, {
  async onOpened(scope) {
    const source = scope.getData()!;
    scope.setState({ title: '合并「' + source.name + '」' });
    await mergeFormApi.resetForm();
    if (!scope.isCurrent()) return;
    try {
      const list = await tagOptions();
      if (!scope.isCurrent()) return;
      targets.value = list.filter(t => t.type === 'Normal' && t.id !== source.id && t.isEnabled);
      if (!targets.value.length) throw new Error('暂无其他启用的普通标签。');
    } catch (e) {
      if (scope.isCurrent()) problem.value = (e as Error).message;
      throw e;
    }
  },
  async onConfirm(scope) {
    const input = await mergeFormApi.validateAndGetValues();
    if (!input || !scope.isCurrent()) return;
    problem.value = '';
    conflicts.value = [];
    try {
      const receipt = await mergeTags(scope.getData()!.id, input.target);
      if (!scope.isCurrent()) return;
      message.success('合并任务已登记 ' + receipt.taskId);
    } catch (e) {
      if (!scope.isCurrent()) return;
      problem.value = (e as Error).message;
      if (e instanceof FileError && e.code === 'Nexus.File:TagMergeConflict' && Array.isArray(e.data?.conflicts)) {
        conflicts.value = e.data.conflicts;
      }
      return;
    }
    await scope.close();
    await refresh();
  },
});
function startMerge(row: TagItem) {
  targets.value = [];
  problem.value = '';
  conflicts.value = [];
  mergeModalApi.open(row);
}
</script>

<template>
  <div>
    <ManagementPage v-show="!parent" title="标签管理" description="普通标签可直接关联文件，分类标签通过子标签记录具体值。"
      :error="error" :busy="busy" @read="read">
      <template #actions><Button type="primary" :disabled="busy" @click="edit()">新增标签</Button></template>
      <Grid>
        <template #status="{ row }"><Tag :color="row.isEnabled ? 'success' : 'default'">{{ row.isEnabled ? '已启用' : '已停用' }}</Tag></template>
        <template #actions="{ row }">
          <Button type="link" :disabled="busy" @click="edit(row)">编辑</Button>
          <Button v-if="row.type === 'Normal'" type="link" :disabled="busy" @click="startMerge(row)">合并</Button>
          <Button v-else type="link" :disabled="busy" @click="parent = row">子标签</Button>
          <Button type="link" :disabled="busy" @click="act(() => toggleTag(row))">{{ row.isEnabled ? '停用' : '启用' }}</Button>
          <Popconfirm title="确认删除此标签？" ok-text="确认删除" @confirm="act(() => deleteTag(row))">
            <Button type="link" danger :disabled="busy">删除</Button>
          </Popconfirm>
        </template>
      </Grid>
    </ManagementPage>
    <ManagementPage v-if="parent" :title="parent.name + ' · 子标签'" description="子标签值区分大小写，保留原有分隔符。"
      :error="valueError" :busy="valueBusy" @read="readValues">
      <template #actions>
        <Button @click="parent = undefined">返回标签</Button>
        <Button type="primary" :disabled="valueBusy || !parent.isEnabled" @click="valueReady = false; valueModalApi.open(parent)">新增子标签</Button>
      </template>
      <ValueGrid>
        <template #status="{ row }"><Tag :color="row.isEnabled ? 'success' : 'default'">{{ row.isEnabled ? '已启用' : '已停用' }}</Tag></template>
        <template #actions="{ row }">
          <Button type="link" :disabled="valueBusy" @click="changeValue(() => toggleTag(row))">{{ row.isEnabled ? '停用' : '启用' }}</Button>
          <Popconfirm title="确认删除此子标签？" ok-text="确认删除" @confirm="changeValue(() => deleteTag(row))">
            <Button type="link" danger :disabled="valueBusy">删除</Button>
          </Popconfirm>
        </template>
      </ValueGrid>
    </ManagementPage>
    <TagModal><TagForm v-show="ready" /></TagModal>
    <ValueModal><ValueForm v-show="valueReady" /></ValueModal>
    <MergeModal>
      <MergeForm />
      <p>规则引用将改为目标标签。后台迁移完成后源标签将停用，任务不可取消。</p>
      <Alert v-if="problem" type="warning" :message="problem" />
      <div v-if="conflicts.length" class="mt-3">
        请先在 <RouterLink to="/rules">目录配置</RouterLink> 调整以下冲突规则
        <ul><li v-for="item in conflicts" :key="item.id">{{ item.name }}（{{ item.isEnabled ? '启用' : '停用' }}）</li></ul>
      </div>
    </MergeModal>
  </div>
</template>
