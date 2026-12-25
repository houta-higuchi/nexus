<script setup lang="ts">
import { fileFailure } from '#/api/file/errors';
import type { FileFilters, FileItem, FileSort, Page } from '#/api/file';
import type { BatchInput, Failure, Progress } from '#/api/file/batch';
import { computed, onScopeDispose, ref } from 'vue';
import { Pagination } from 'ant-design-vue';
import { ListChecks } from 'lucide-vue-next';
import { downloadUrl, getFiles, resolvePath } from '#/api/file';
import { getBatch, getFailures, submitBatch } from '#/api/file/batch';
import { readTags } from '#/utils/file-tags';
import { useForm, useModal } from '#/hooks';
import { batchForm, batchModal, type BatchForm } from '../config/batch';

const props = withDefaults(defineProps<{
  selected?: string[]; items?: FileItem[]; sort?: FileSort; total: number; matching?: FileFilters;
  disabled: boolean; recycledIds?: string[];
}>(), { selected: () => [], items: () => [], sort: 'name', matching: () => ({}) });
const recycle = computed(() => props.recycledIds != null);
const pageIds = computed(() => props.recycledIds ?? props.items.map(f => f.fileId));
const emit = defineEmits<{ finished: [] }>();
const error = ref('');
const ready = ref(false);
const [FileBatchForm, fileBatchFormApi] = useForm<BatchForm>(computed(() =>
  batchForm(props.selected.length, pageIds.value.length, props.total, recycle.value)));
const [FileBatchModal, fileBatchModalApi] = useModal(batchModal, {
  async onOpened(scope) {
    error.value = '';
    await fileBatchFormApi.resetForm();
    if (scope.isCurrent()) ready.value = true;
  },
  async onConfirm(scope) {
    const values = await fileBatchFormApi.validateAndGetValues();
    if (!values || !scope.isCurrent()) return;
    try {
      if (values.operation === 'Download') {
        const selection = values.scope;
        await scope.close();
        void download(selection);
        return;
      }
      const input = await makeRequest(values, recycle.value ? 'Restore' : values.operation);
      if (!scope.isCurrent()) return;
      const { taskId } = await submitBatch(input);
      if (!scope.isCurrent()) return;
      await scope.close();
      start(taskId);
    } catch (e) {
      if (scope.isCurrent()) error.value = (e as Error).message;
    }
  },
});

function open() {
  ready.value = false;
  fileBatchModalApi.setState({ title: recycle.value ? '批量恢复' : '批量操作' });
  fileBatchModalApi.open();
}

async function folder(path?: string) {
  const id = (await resolvePath(path ?? '')).at(-1)?.id;
  if (!id) throw new Error('请输入有效的目录路径');
  return id;
}

async function makeRequest(values: BatchForm, operation: BatchInput['operation']) {
  const { scope } = values;
  const input: BatchInput = { operation };
  if (scope === 'all') input.matching = props.matching;
  else input.fileIds = scope === 'page' ? pageIds.value : props.selected;
  if (operation === 'Move') input.fromDirectoryId = await folder(values.from);
  if (operation === 'Link' || operation === 'Move') input.directoryId = await folder(values.target);
  if (operation === 'Unlink') input.directoryId = await folder(values.from);
  if (operation === 'AddTags' || operation === 'RemoveTags') {
    input.tags = readTags(values.tags);
    if (!input.tags?.length || input.tags.some(t => !t.name.trim() || t.value === '')) throw new Error('请检查标签内容');
  }
  return input;
}

const downloading = ref(false);
const downloadState = ref('');
async function download(scope: BatchForm['scope']) {
  const current = ++generation;
  task.value = '';
  downloading.value = true;
  const query = { ...props.matching, sort: props.sort };
  const initial = scope === 'selected' ? props.items.filter(i => props.selected.includes(i.fileId)) : props.items;
  const count = scope === 'all' ? props.total : initial.length;
  let sent = 0;
  downloadState.value = '正在准备下载';
  try {
    for (let page = 1; current === generation && sent < count && downloading.value; page++) {
      const items = scope === 'all' ? (await getFiles({ ...query, page })).items : initial;
      if (!items.length || current !== generation) break;
      for (const file of items) {
        if (current !== generation || !downloading.value || sent >= count) return;
        const link = document.createElement('a');
        link.href = downloadUrl(file.fileId, file.versionId);
        link.download = file.fileName;
        link.click();
        downloadState.value = '已发起 ' + ++sent + ' 个下载';
        if (sent < count) await new Promise(resolve => setTimeout(resolve, 300));
      }
    }
  } catch {
    if (current === generation) downloadState.value = '列表读取失败，已发起 ' + sent + ' 个下载';
  } finally {
    if (current === generation) downloading.value = false;
  }
}

const task = ref('');
const progress = ref<Progress>();
const failures = ref<Page<Failure>>();
const page = ref(1);
const pending = ref(false);
const readError = ref(false);
let timer: ReturnType<typeof setTimeout> | undefined;
let generation = 0;

function start(id: string) {
  downloadState.value = '';
  page.value = 1;
  task.value = id;
  progress.value = failures.value = undefined;
  pending.value = true;
  void read(1);
}

async function read(n: number) {
  const current = ++generation;
  readError.value = false;
  try {
    const result = await getBatch(task.value);
    if (current !== generation) return;
    progress.value = result;
    if (!['Cancelled', 'Failed', 'Completed'].includes(result.status)) {
      timer = setTimeout(() => read(n), 1200);
      return;
    }
    if (pending.value) {
      pending.value = false;
      emit('finished');
    }
    if (result.failed) {
      const data = await getFailures(task.value, n);
      if (current !== generation) return;
      page.value = n;
      failures.value = data;
    }
  } catch {
    if (current === generation) readError.value = true;
  }
}

onScopeDispose(() => { downloading.value = false; generation++; clearTimeout(timer); });
</script>

<template>
  <div class="batch" @keydown.stop>
    <button type="button" :disabled="disabled || !pageIds.length || pending || downloading" @click="open"><ListChecks :size="16" />{{ recycle ? '批量恢复' : '批量操作' }}</button>
    <FileBatchModal>
      <p v-if="recycle" class="mb-4">将恢复所选范围内的文件及历史版本。全部匹配将恢复整个回收站。</p>
      <p v-else class="mb-4">只处理文件。全部匹配按任务运行时的查询分批读取，排除任务提交后新建的文件。删除将所有版本移入回收站。下载请允许浏览器下载多个文件，并在浏览器中查看结果。</p>
      <div :inert="!ready"><FileBatchForm /></div>
      <p v-if="error" role="alert">{{ error }}</p>
    </FileBatchModal>
    <span v-if="downloadState" aria-live="polite">{{ downloadState }}</span>
    <button v-if="downloading" @click="downloading = false">停止后续下载</button>
    <section v-if="task" aria-live="polite">
      <span v-if="progress">
        {{ pending ? '处理中' : progress.status === 'Cancelled' ? '已取消' : progress.status === 'Failed' ? '执行失败' : '已完成' }}
        · 已处理 {{ progress.processed }} · 失败 {{ progress.failed }} {{ fileFailure(progress.lastError) }}
      </span>
      <span v-else>已提交任务</span>
      <button v-if="readError" @click="read(page)">重试读取进度</button>
      <details v-if="failures?.items.length" open>
        <summary>失败明细</summary>
        <p v-for="item in failures.items" :key="item.fileId">{{ item.fileId }} · {{ fileFailure(item.error) }}</p>
        <Pagination v-if="failures.total > 20" :current="page" :total="failures.total" simple :page-size="20" @change="read" />
      </details>
    </section>
  </div>
</template>

<style scoped>
.batch > button { cursor: pointer; }
.batch > button:disabled { opacity: .4; cursor: default; }
.batch, .batch > button { display: flex; align-items: center; gap: 6px; }
section { color: hsl(var(--muted-foreground)); max-height: 96px; overflow: auto; }
</style>
