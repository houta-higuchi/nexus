<script setup lang="ts">
import type { PreviewTarget } from '#/api/file/preview';
import type { FileDetail, Operation, Source, Version } from '#/api/file';
import { ref, watch } from 'vue';
import { Download, X } from 'lucide-vue-next';
import { message, Modal, Pagination } from 'ant-design-vue';
import { downloadUrl, getFile, getHistory, getSources, getVersions, restoreVersion } from '#/api/file';
import { operations, sizeText, tabs, timeText } from '../config/display';

const props = defineProps<{ fileId: string; locations: boolean }>();
const emit = defineEmits<{ close: []; preview: [target: PreviewTarget]; open: [id: string]; restored: [] }>();
const tab = ref<typeof tabs[number]>('基本信息');
const detail = ref<FileDetail>();
const versions = ref<Version[]>([]);
const history = ref<Operation[]>([]);
const sources = ref<Source[]>([]);
const page = ref(1);
const total = ref(0);
const loading = ref(false);
const error = ref('');
let generation = 0;

async function read(next = tab.value, number = 1) {
  const request = ++generation;
  tab.value = next;
  page.value = number;
  total.value = 0;
  error.value = '';
  loading.value = true;
  const id = props.fileId;
  try {
    if (!detail.value) {
      const data = await getFile(id);
      if (request !== generation) return;
      detail.value = data;
    }
    if (next === '所属目录') {
      const result = await getSources(id, number);
      if (request !== generation) return;
      sources.value = result.items;
      total.value = result.total;
    } else if (next === '历史版本') {
      const result = await getVersions(id, number);
      if (request !== generation) return;
      versions.value = result.items;
      total.value = result.total;
    } else if (next === '操作记录') {
      const result = await getHistory(id, number);
      if (request !== generation) return;
      history.value = result.items;
      total.value = result.total;
    }
  } catch (e) {
    if (request === generation) error.value = (e as Error).message;
  } finally {
    if (request === generation) loading.value = false;
  }
}

function restore(version: Version) {
  const current = detail.value;
  if (!current) return;
  Modal.confirm({
    title: '恢复 V' + version.version + '？',
    content: '保留全部历史版本，基于当前 V' + current.version + ' 追加一个新版本。',
    cancelText: '取消', okText: '生成新版本',
    async onOk() {
      try {
        await restoreVersion(current.fileId, version.versionId, current.version);
        message.success('已恢复为新版本');
        emit('restored');
      } catch (e) {
        message.error((e as Error).message);
      }
    },
  });
}

watch(() => [props.fileId, props.locations], () => {
  detail.value = undefined;
  void read(props.locations ? '所属目录' : '基本信息');
}, { immediate: true });
</script>

<template>
  <aside class="info" aria-label="文件详情">
    <header>
      <strong>{{ detail?.fileName ?? '文件详情' }}</strong>
      <button title="关闭详情" @click="emit('close')"><X :size="18" /></button>
    </header>
    <div class="tabs">
      <button v-for="item in tabs" :key="item" :aria-pressed="tab === item" @click="read(item)">{{ item }}</button>
    </div>
    <div v-if="loading">正在读取…</div>
    <div v-else-if="error" role="alert">{{ error }}<button @click="read(tab, page)">重试读取</button></div>
    <template v-else-if="detail">
      <template v-if="tab === '基本信息'">
        <div class="actions">
          <a :href="'#/explorer?fileId=' + detail.fileId">内部链接</a>
          <a :href="downloadUrl(detail.fileId)" download>下载当前版本</a>
        </div>
        <dl>
          <dt>文件 ID</dt><dd>{{ detail.fileId }}</dd>
          <dt>文件大小</dt><dd>{{ sizeText(detail.size) }}（{{ detail.size }} 字节）</dd>
          <dt>格式</dt><dd>{{ detail.extension || '—' }}</dd>
          <dt>当前版本</dt><dd>V{{ detail.version }}</dd>
          <dt>描述</dt><dd>{{ detail.description || '—' }}</dd>
          <dt>上传人 ID</dt><dd>{{ detail.creatorId || '未记录' }}</dd>
          <dt>来源</dt><dd>{{ detail.properties?.source ?? '未记录' }}</dd>
          <dt>创建时间</dt><dd>{{ timeText(detail.creationTime) }}</dd>
          <dt>修改日期</dt><dd>{{ timeText(detail.modifiedAt) }}</dd>
          <dt>标签</dt><dd>{{ detail.tags.map(t => t.value ? t.name + ' · ' + t.value : t.name).join('、') || '—' }}</dd>
        </dl>
        <strong>扩展属性</strong>
        <pre>{{ JSON.stringify(detail.properties, null, 2) }}</pre>
      </template>
      <p v-else-if="!total">暂无{{ tab }}</p>
      <template v-else-if="tab === '所属目录'">
        <article v-for="item in sources" :key="item.directoryId + item.ruleId">
          <button class="text-primary" @click="emit('open', item.directoryId)">{{ item.directoryName }}</button>
          <p>{{ item.sourceType === 'Manual' ? '手动关联' : '自动归档 · ' + item.ruleId }}</p>
        </article>
      </template>
      <template v-else-if="tab === '历史版本'">
        <article v-for="item in versions" :key="item.versionId">
          <strong>V{{ item.version }} · {{ sizeText(item.size) }}</strong>
          <p>{{ item.originalFileName }} · {{ timeText(item.creationTime) }}</p>
          <p>{{ item.description || '暂无说明' }}</p>
          <div class="actions">
            <button @click="emit('preview', { ...item, fileId: detail.fileId, fileName: item.originalFileName })">预览 V{{ item.version }}</button>
            <a :href="downloadUrl(detail.fileId, item.versionId)" download><Download :size="14" />下载 V{{ item.version }}</a>
            <button v-if="item.version !== detail.version" @click="restore(item)">恢复 V{{ item.version }}</button>
          </div>
        </article>
      </template>
      <template v-else>
        <article v-for="item in history" :key="item.id">
          <strong>{{ operations[item.operation] ?? item.operation }}</strong>
          <p>{{ timeText(item.occurredAt) }} · {{ item.actorId ?? '系统或匿名' }}</p>
          <p v-if="item.name">{{ item.name }}</p>
          <p v-if="item.relatedId">关联对象 {{ item.relatedId }}</p>
          <p v-if="item.sourceId">来源 {{ item.sourceId }}</p>
        </article>
      </template>
      <Pagination v-if="total > 20" simple :current="page" :total="total" :page-size="20" @change="read(tab, $event)" />
    </template>
  </aside>
</template>

<style scoped>
.info { width: 350px; max-width: 100%; flex: none; overflow: auto; padding: 18px; border-left: 1px solid hsl(var(--border)); overflow-wrap: anywhere; font-size: 13px; background: hsl(var(--background)); }
header, .tabs, .actions, a { display: flex; align-items: center; gap: 8px; }
header { justify-content: space-between; font-size: 16px; }
.tabs { margin: 18px 0; justify-content: space-between; border-bottom: 1px solid hsl(var(--border)); }
.tabs button { padding-bottom: 10px; }
button[aria-pressed=true] { color: hsl(var(--primary)); border-bottom: 2px solid currentColor; }
article { border-bottom: 1px solid hsl(var(--border)); padding: 12px 0; }
dl { display: grid; grid-template-columns: 74px 1fr; gap: 12px; margin: 15px 0 22px; }
dt, article p { color: hsl(var(--muted-foreground)); }
pre { white-space: pre-wrap; margin-top: 8px; }
.actions { gap: 16px; margin-top: 10px; color: hsl(var(--primary)); }
@media (max-width: 1250px) {
  .info { position: absolute; inset: 0 0 0 auto; z-index: 2; box-shadow: -4px 0 18px #0001; }
}
</style>
