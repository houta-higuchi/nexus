<script setup lang="ts">
import type { FileItem } from '#/api/file';
import type { Transfer } from './queue';

import { computed, ref } from 'vue';
import { useUserStore } from '@vben/stores';
import { ArrowUpFromLine, FileText, FolderOpen, ListRestart, MapPin, UploadCloud } from 'lucide-vue-next';
import { group, groups, progress } from './config/display';
import { sizeText } from '../explorer/config/display';
import { useRoute } from 'vue-router';
import { getFile, getPath, resolvePath } from '#/api/file';
import { useForm, useModal } from '#/hooks';
import { cancel, correct, pause, personalList, reselect, run, storageError } from './queue';
import { correctionForm, correctionModal, uploadForm, uploadModal, versionForm, versionModal } from './config/form';
import FilePicker from './FilePicker.vue';

const route = useRoute();
const owner = String(useUserStore().userInfo!.userId);
const transfers = personalList(owner);
const filter = ref<typeof groups[number]>('全部传输');
const visible = computed(() => transfers.filter(item => filter.value === '全部传输' || group(item) === filter.value));
const append = computed(() => typeof route.query.append === 'string' ? route.query.append : undefined);
const conflict = (item: Transfer) => item.phase === '上传失败' && item.code === 'Nexus.File:VersionConflict';
const failed = computed(() => transfers.filter(item => item.phase === '上传失败' && !conflict(item)));
const version = ref<FileItem>();
const target = ref('');
const error = ref('');
function readTags(text: string) {
  return (text || '').split(/\r?\n/).filter(line => line.trim()).map(line => {
    const split = line.indexOf(':');
    return split < 0 ? { name: line.trim() } : { name: line.slice(0, split).trim(), value: line.slice(split + 1) };
  });
}

const [UploadForm, form] = useForm<{ tags: string; description: string; mode: string }>(computed(() => append.value ? versionForm : uploadForm));
const [UploadModal, modal] = useModal<{ files: File[]; directoryId?: string; append?: string }>(uploadModal, {
  async onOpened(scope) {
    target.value = '';
    error.value = '';
    version.value = undefined;
    await form.resetForm();
    const id = scope.getData()?.directoryId;
    try {
      if (scope.getData()?.append) {
        const file = await getFile(scope.getData()!.append!);
        if (!scope.isCurrent()) return;
        version.value = file;
        target.value = file.fileName + ' · V' + file.version;
        return;
      }
      const path = id ? await getPath(id) : [];
      if (scope.isCurrent()) target.value = path.length ? '/' + path.map(d => d.name).join('/') : '全部文件';
    } catch (e) {
      if (scope.isCurrent()) error.value = (e as Error).message;
      throw e;
    }
  },
  async onConfirm(scope) {
    const values = await form.validateAndGetValues();
    if (!values || !scope.isCurrent()) return;
    const { files, directoryId } = scope.getData()!;
    const tags = readTags(values.tags);
    filter.value = '全部传输';
    const items: Transfer[] = files.map(file => ({
      file, owner, ordinary: values.mode === 'form', size: file.size, requestId: crypto.randomUUID(), path: file.webkitRelativePath || file.name,
      destination: version.value ? {
        fileId: version.value.fileId, baseVersion: version.value.version, versionDescription: values.description,
      } : { directoryId, tags }, phase: '等待上传', bytes: 0, speed: 0,
    }));
    transfers.unshift(...items);
    void run(transfers.slice(0, items.length));
    await scope.close();
  },
});

function select(files: File[]) {
  const id = route.query.directoryId;
  modal.open({ files, append: append.value, directoryId: typeof id === 'string' ? id : undefined });
}
const confirmation = ref('');
const [VersionModal, versionApi] = useModal<Transfer>(versionModal, {
  async onOpened(scope) {
    confirmation.value = '';
    error.value = '';
    const { destination } = scope.getData()!;
    if (!('fileId' in destination)) throw new Error('请选择文件');
    try {
      const file = await getFile(destination.fileId);
      if (!scope.isCurrent()) return;
      version.value = file;
      confirmation.value = file.fileName + ' 的基础版本从 V' + destination.baseVersion + ' 改为 V' + file.version + '，继续追加？';
    } catch (e) {
      if (scope.isCurrent()) error.value = (e as Error).message;
      throw e;
    }
  },
  async onConfirm(scope) {
    try {
      await correct(scope.getData()!, { baseVersion: version.value!.version });
      if (scope.isCurrent()) await scope.close();
    } catch (e) {
      if (scope.isCurrent()) error.value = (e as Error).message;
    }
  },
});

const [CorrectionForm, correction] = useForm<{ path: string; tags: string }>(correctionForm);
const ready = ref(false);
const [CorrectionModal, correctionApi] = useModal<Transfer>(correctionModal, {
  async onOpened(scope) {
    ready.value = false;
    error.value = '';
    await correction.resetForm();
    const { destination } = scope.getData()!;
    if (!('tags' in destination)) throw new Error('仅支持新文件');
    let path = '';
    try {
      if (destination.directoryId) path = '/' + (await getPath(destination.directoryId)).map(d => d.name).join('/');
    } catch (e) {
      if (!scope.isCurrent()) return;
      error.value = (e as Error).message;
      if ((e as { status?: number }).status !== 404) throw e;
    }
    if (!scope.isCurrent()) return;
    const tags = destination.tags.map(t => t.value === undefined ? t.name : t.name + ':' + t.value).join('\n');
    await correction.setValues({ path, tags });
    if (scope.isCurrent()) ready.value = true;
  },
  async onConfirm(scope) {
    const values = await correction.validateAndGetValues();
    if (!values || !scope.isCurrent()) return;
    try {
      const path = values.path ? await resolvePath(values.path) : [];
      if (!scope.isCurrent()) return;
      await correct(scope.getData()!, { directoryId: path.at(-1)?.id ?? null, tags: readTags(values.tags) });
      if (scope.isCurrent()) await scope.close();
    } catch (e) {
      if (scope.isCurrent()) error.value = (e as Error).message;
    }
  },
});
</script>

<template>
  <section class="transfers">
    <header>
      <h1><ArrowUpFromLine :size="20" />传输列表</h1>
      <RouterLink to="/explorer"><FolderOpen :size="16" />文件资源管理器</RouterLink>
    </header>
    <p role="alert" v-if="storageError">{{ storageError }}</p>
    <CorrectionModal>
      <CorrectionForm v-show="ready" />
      <p v-if="error" role="alert">{{ error }}</p>
    </CorrectionModal>
    <VersionModal>
      <p>{{ confirmation }}</p>
      <p v-if="error" role="alert">{{ error }}</p>
    </VersionModal>
    <UploadModal>
      <p class="mb-3">上传到 {{ target }} · {{ modal.getData()?.files.length }} 个文件</p>
      <UploadForm v-show="target" />
      <p class="text-muted-foreground text-xs">普通上传一次发送整个文件，受网关请求大小限制。大文件请使用分片续传。</p>
      <p v-if="error" role="alert">{{ error }}</p>
    </UploadModal>
    <main>
      <div class="actions">
        <FilePicker :append="!!append" @select="select" />
        <FilePicker v-if="!append" folder @select="select" />
        <RouterLink v-if="append || route.query.directoryId" to="/transfers">返回全部文件上传</RouterLink>
        <button class="retry" :disabled="!failed.length" @click="run(failed)"><ListRestart :size="16" />仅重试失败项</button>
      </div>
      <nav aria-label="传输状态">
        <button v-for="name in groups" :key="name" :aria-pressed="filter === name" @click="filter = name">
          {{ name }} <small>{{ name === '全部传输' ? transfers.length : transfers.filter(item => group(item) === name).length }}</small>
        </button>
      </nav>
      <div v-if="!visible.length" class="empty">
        <UploadCloud :size="44" :stroke-width="1.4" />
        <strong>{{ transfers.length ? '此分组暂无传输' : '暂无上传记录' }}</strong>
        <span v-if="!transfers.length">选择文件或整个文件夹，上传前可统一添加标签。</span>
      </div>
      <ul v-else>
        <li v-for="item in visible" :key="item.requestId" :data-status="group(item)">
          <div class="identity">
            <FileText class="symbol" :size="22" />
            <div>
              <strong>{{ item.path }}</strong>
              <small>{{ item.ordinary ? '普通上传' : '分片续传' }} · {{ 'fileId' in item.destination ? '追加版本' : '新文件' }}</small>
              <p v-if="item.error" role="alert">{{ item.error }}</p>
            </div>
          </div>
          <div class="amount">
            <div><span>{{ sizeText(item.bytes) }} / {{ sizeText(item.size) }}</span>
              <span v-if="item.speed">{{ sizeText(item.speed) }}/s</span>
              <span v-else>{{ progress(item) }}%</span>
            </div>
            <progress :value="progress(item)" max="100" :aria-label="item.path" />
          </div>
          <div class="phase">
            <span>{{ item.phase }}</span>
            <strong v-if="item.result">V{{ item.result.version }}</strong>
          </div>
          <div class="controls">
            <button v-if="item.phase === '上传失败' && 'tags' in item.destination" @click="correctionApi.open(item)">修正元数据</button>
            <button v-if="conflict(item)" @click="versionApi.open(item)">确认基础版本</button>
            <button v-if="item.phase === '正在上传'" @click="pause(item)">暂停</button>
            <button v-if="item.phase === '已暂停'" @click="run([item])">继续</button>
            <FilePicker v-if="!item.file && !conflict(item) && ['待选原件', '上传失败'].includes(item.phase)" reselect @select="files => reselect(item, files[0]!)" />
            <button v-if="item.phase === '上传失败' && !conflict(item)" @click="run([item])">重试</button>
            <button v-if="item.polling || ['正在上传', '已暂停', '上传失败', '待选原件'].includes(item.phase)" @click="cancel(item)">取消</button>
            <RouterLink v-if="item.result" :to="{ path: '/explorer', query: { fileId: item.result.fileId } }">
              <MapPin :size="15" />定位文件
            </RouterLink>
          </div>
        </li>
      </ul>
      <footer>仅显示当前账号在本浏览器的传输记录。关闭浏览器后，续传时需重选原文件。</footer>
    </main>
  </section>
</template>

<style scoped src="./transfers.css"></style>
