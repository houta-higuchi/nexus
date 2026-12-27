<script setup lang="ts">
import type { Directory, FileFilters, FileItem, FileSort, Page } from '#/api/file';
import type { PreviewTarget } from '#/api/file/preview';

import { computed, onMounted, ref, watch } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { useAccessStore, useUserStore } from '@vben/stores';
import { Modal, Pagination, message } from 'ant-design-vue';
import {
  ArrowUp, ChevronLeft, ChevronRight, ClipboardPaste, Copy, Download, Folder, FolderPlus, Folders,
  PanelRight, Info, LayoutDashboard, LayoutGrid, Link2, List, ListTree, MapPin, Pencil, RotateCw, Scissors,
  Table2, Trash2, Unlink, Upload, X,
} from 'lucide-vue-next';

import {
  FileError, addSource, copyFile, deleteDirectory, deleteFile, downloadUrl, getDirectories, getFiles,
  getPath, moveSource, removeSource, renameFile, resolvePath, saveDirectory,
} from '#/api/file';
import { useForm, useModal } from '#/hooks';
import { copyForm, copyModal, nameForm, nameModal } from './config/editor';
import FileDetails from './components/FileDetails.vue';
import FileBatch from './components/FileBatch.vue';
import FileSearch from './components/FileSearch.vue';
import FolderTree from './components/FolderTree.vue';
import FilePreview from './components/FilePreview.vue';
import FileThumbnail from './components/FileThumbnail.vue';
import { shortcuts, sizeText, timeText } from './config/display';

type Place = 'directory' | 'all' | 'unfiled' | 'recent';
type Location = { place: Place; id?: string };
type Entry = { id: string; name: string; dir?: Directory; file?: FileItem };

const access = useAccessStore();
const route = useRoute();
const router = useRouter();
const linkedId = computed(() => typeof route.query.fileId === 'string' ? route.query.fileId : undefined);
const details = ref(false);
const locations = ref(false);
function clearLink() {
  if (linkedId.value) void router.replace({ query: { ...route.query, fileId: undefined } });
}

function closeDetails() {
  details.value = false;
  clearLink();
}

const previewPane = ref(false);
const preview = ref<PreviewTarget>();
const [PreviewModal, previewModalApi] = useModal({
  class: 'w-[86vw] h-[80vh]', contentClass: 'p-0', footer: false, fullscreenButton: true,
}, { onClosed() { preview.value = undefined; } });

function openPreview(target: PreviewTarget) {
  preview.value = target;
  previewModalApi.setState({ title: target.fileName + ' · V' + target.version, fullscreen: false });
  previewModalApi.open();
}

function togglePreview() {
  closeDetails();
  previewPane.value = !previewPane.value;
}

function inspect(item: Entry, showLocations = false) {
  previewPane.value = false;
  if (item.dir) return openDirectory(item.id);
  selection.value = [item.id];
  details.value = true;
  locations.value = showLocations;
}

const selection = ref<string[]>([]);
const selected = computed(() => entries.value.filter(e => selection.value.includes(e.id)));
const single = computed(() => selected.value.length === 1 ? selected.value[0] : undefined);
const treeRevision = ref(0);
let anchor = -1;

const user = useUserStore();
const storageKey = 'file:last-directory:' + user.userInfo?.userId;
const loading = ref(false);
const error = ref('');
const place = ref<Place>('all');
const path = ref<Directory[]>([]);
const parentId = computed(() => path.value.at(-1)?.id);
const locationName = computed(() => place.value === 'directory'
  ? '/' + path.value.map(d => d.name).join('/')
  : shortcuts.find(s => s.key === place.value)?.title);
const address = ref('');
const trail = ref<Location[]>([]);
const position = ref(-1);
let generation = 0;

// 目录和文件分别翻页，共享三种布局和选择。
const view = ref<'details' | 'icons' | 'list'>('details');
const sort = ref<FileSort>('modified');
const folderPage = ref(1);
const filePage = ref(1);
const folders = ref<Page<Directory>>({ items: [], total: 0 });
const files = ref<Page<FileItem>>({ items: [], total: 0 });
const entries = computed<Entry[]>(() => [
  ...folders.value.items.map(dir => ({ id: dir.id, name: dir.name, dir })),
  ...files.value.items.map(file => ({ id: file.fileId, name: file.fileName, file })),
]);

async function readPage<T>(page: number, load: (n: number) => Promise<Page<T>>) {
  const result = await load(page);
  const last = Math.max(1, Math.ceil(result.total / 20));
  return page > last ? { page: last, data: await load(last) } : { page, data: result };
}

const search = ref<FileFilters>();
const matching = computed<FileFilters>(() => search.value ?? {
  directoryId: parentId.value, unfiled: place.value === 'unfiled',
});
// 子树和跨目录搜索不保证文件直接关联到地址栏目录。
const sourceId = computed(() => matching.value.includeDescendants ? undefined : matching.value.directoryId);
function applySearch(value?: FileFilters) {
  search.value = value;
  filePage.value = 1;
  void refresh();
}

async function refresh() {
  const ticket = ++generation;
  menu.value = undefined;
  selection.value = [];
  anchor = -1;
  error.value = '';
  loading.value = true;
  const dir = parentId.value;
  const query = { ...matching.value, sort: sort.value };
  try {
    const [children, documents] = await Promise.all([
      !search.value && place.value === 'directory' ? readPage(folderPage.value, p => getDirectories(dir, p)) : undefined,
      search.value || place.value !== 'directory' || dir ? readPage(filePage.value, p => getFiles({ ...query, page: p })) : undefined,
    ]);
    if (ticket !== generation) return;
    folders.value = children?.data ?? { items: [], total: 0 };
    files.value = documents?.data ?? { items: [], total: 0 };
    folderPage.value = children?.page ?? 1;
    filePage.value = documents?.page ?? 1;
  } catch {
    if (ticket === generation) error.value = '列表读取失败，请检查文件服务后重试。';
  } finally {
    if (ticket === generation) loading.value = false;
  }
}

async function navigate(target: Location, index?: number, typed?: string, restoring = false) {
  const ticket = ++generation;
  loading.value = true;
  try {
    const chain = typed !== undefined ? await resolvePath(typed) : target.id ? await getPath(target.id) : [];
    if (generation !== ticket) return;
    if (!restoring) clearLink();
    search.value = undefined;
    place.value = target.place;
    path.value = chain;
    address.value = locationName.value ?? '';
    if (index === undefined) {
      trail.value.splice(position.value + 1, Infinity, { place: place.value, id: parentId.value });
      position.value++;
    } else position.value = index;
    try {
      if (parentId.value) localStorage.setItem(storageKey, parentId.value);
      else localStorage.removeItem(storageKey);
    } catch { /* 浏览器关闭持久存储时仅使用本页历史。 */ }
    sort.value = place.value === 'recent' ? 'created' : place.value === 'directory' ? 'name' : 'modified';
    filePage.value = folderPage.value = 1;
    await refresh();
  } catch (e) {
    if (ticket !== generation) return;
    if (restoring && target.id && e instanceof FileError && e.status === 404) {
      return navigate({ place: 'all' }, undefined, undefined, true);
    }
    loading.value = false;
    error.value = e instanceof Error ? e.message : '无法打开目录';
  }
}

function openDirectory(id?: string) {
  return navigate({ place: 'directory', id });
}

function step(index: number) {
  const next = trail.value[index];
  if (next) void navigate(next, index);
}

function select(item: Entry, event: MouseEvent) {
  clearLink();
  locations.value = false;
  const index = entries.value.indexOf(item);
  if (event.shiftKey && anchor >= 0) {
    selection.value = entries.value.slice(Math.min(index, anchor), Math.max(index, anchor) + 1).map(e => e.id);
    return;
  }
  anchor = index;
  if (event.ctrlKey || event.metaKey) {
    selection.value = selection.value.includes(item.id)
      ? selection.value.filter(id => id !== item.id) : [...selection.value, item.id];
  } else selection.value = [item.id];
}

// 新建文件夹、重命名
const editorError = ref('');
const [NameForm, nameFormApi] = useForm<{ name: string }>(nameForm);
const [NameModal, nameModalApi] = useModal<Entry>(nameModal, {
  async onOpened(scope) {
    await nameFormApi.resetForm();
    const item = scope.getData();
    if (item && scope.isCurrent()) await nameFormApi.setValues({ name: item.name });
  },
  async onConfirm(scope) {
    const values = await nameFormApi.validateAndGetValues();
    if (!values || !scope.isCurrent()) return;
    const item = scope.getData();
    try {
      if (item?.file) await renameFile(item.id, values.name);
      else await saveDirectory(values.name, item?.dir ? item.dir.parentId : parentId.value, item?.id);
    } catch (e) {
      if (scope.isCurrent()) editorError.value = (e as Error).message;
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    if (!item?.file) treeRevision.value++;
    await refresh();
  },
});

function edit(item?: Entry) {
  editorError.value = '';
  nameModalApi.setState({ title: item ? '重命名' : parentId.value ? '新建文件夹' : '新建根级文件夹' });
  nameModalApi.open(item);
}

// 右键、拖拽和剪贴板共用一次操作的来源快照。
type Action = 'copy' | 'move' | 'link';
type Clipboard = { action: Action; item: Entry; from?: string };
const menu = ref<{ left: string; top: string }>();
const clipboard = ref<Clipboard>();
const busy = ref(false);
let dragged: Entry | undefined;

function contextMenu(item: Entry, event: MouseEvent) {
  selection.value = [item.id];
  anchor = entries.value.indexOf(item);
  menu.value = {
    left: Math.max(0, Math.min(event.clientX, window.innerWidth - 185)) + 'px',
    top: Math.max(0, Math.min(event.clientY, window.innerHeight - 355)) + 'px',
  };
}

function remember(action: Action) {
  const item = single.value;
  if (!item || busy.value || (action !== 'move' && !item.file)
    || (action === 'move' && (item.dir?.isMaintained || (item.file && !sourceId.value)))) return;
  clipboard.value = { item, action, from: sourceId.value };
  menu.value = undefined;
}

async function write(work: () => Promise<unknown>, success: string, structure = false) {
  if (busy.value) return;
  busy.value = true;
  try {
    await work();
    if (structure) treeRevision.value++;
    message.success(success);
    await refresh();
  } catch (e) {
    message.error((e as Error).message);
  } finally {
    busy.value = false;
  }
}

function unlink() {
  const file = single.value?.file;
  const dir = sourceId.value;
  if (file && dir) void write(() => removeSource(file.fileId, dir), '已移除手动关联');
}

const copySource = ref<FileItem>();
const copyError = ref('');
const [CopyForm, copyFormApi] = useForm<{ tags: number[] }>(computed(() =>
  copyForm((copySource.value?.tags ?? []).map((tag, value) => ({
    label: tag.value ? tag.name + ' · ' + tag.value : tag.name, disabled: !tag.isEnabled, value,
  })))));
const [CopyModal, copyModalApi] = useModal<{ source: FileItem; target: string }>(copyModal, {
  onOpened: () => copyFormApi.resetForm(),
  async onConfirm(scope) {
    const data = scope.getData();
    const values = await copyFormApi.validateAndGetValues();
    if (!data || !values || !scope.isCurrent()) return;
    try {
      const tags = data.source.tags.filter((_, i) => values.tags?.includes(i));
      await copyFile(data.source.fileId, data.target, tags);
    } catch (e) {
      if (scope.isCurrent()) copyError.value = (e as Error).message;
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    clipboard.value = undefined;
    message.success('已创建独立副本');
    await refresh();
  },
});

function apply(payload: Clipboard, target: string) {
  const { action, item, from } = payload;
  if (busy.value) return;
  if (action === 'copy' && item.file) {
    copyError.value = '';
    copySource.value = item.file;
    copyModalApi.open({ source: item.file, target });
    return;
  }
  if (action === 'move' && (from === target || item.id === target)) {
    message.warning('请另选目标文件夹');
    return;
  }
  const success = item.dir ? '已移动文件夹' : action === 'link' ? '已添加目录关联' : '已移动手动关联';
  void write(async () => {
    if (item.dir) await saveDirectory(item.name, target, item.id);
    else if (action === 'link') await addSource(item.id, target);
    else if (from) await moveSource(item.id, from, target);
    if (payload === clipboard.value) clipboard.value = undefined;
  }, success, !!item.dir);
}

function paste() {
  if (clipboard.value && parentId.value) apply(clipboard.value, parentId.value);
}

function startDrag(item: Entry, event: DragEvent) {
  selection.value = [item.id];
  dragged = item;
  event.dataTransfer?.setData('text/plain', item.name);
}

function drop(target: string) {
  if (!dragged) return;
  const from = sourceId.value;
  apply({ action: dragged.file && !from ? 'link' : 'move', item: dragged, from }, target);
  dragged = undefined;
}

function confirmDelete(item = single.value, contents = false) {
  if (!item || item.dir?.isMaintained || item.dir?.isRuleRoot || busy.value) return;
  Modal.confirm({
    title: (contents ? '确认删除整个目录树' : '删除') + '「' + item.name + '」？',
    content: item.file ? '所有版本将移入回收站，文件将从所有目录消失。'
      : contents ? '该目录非空。删除子目录和全部关联，保留文件及版本。' : '删除文件夹并解除关联，保留文件及版本。',
    okText: item.file ? '移入回收站' : contents ? '确认删除目录树' : '删除文件夹',
    cancelText: '取消', okType: 'danger',
    async onOk() {
      if (item.file) return write(() => deleteFile(item.id), '已移入回收站');
      busy.value = true;
      try {
        const result = await deleteDirectory(item.id, contents);
        message.success(result.status === 'Pending' ? '删除任务已提交，请在后台任务查看进度' : '已删除文件夹');
        treeRevision.value++;
        await refresh();
      } catch (e) {
        if (e instanceof FileError && e.code === 'Nexus.File:DirectoryNotEmpty' && !contents) {
          busy.value = false;
          confirmDelete(item, true);
        } else message.error((e as Error).message);
      } finally {
        busy.value = false;
      }
    },
  });
}

function keydown(event: KeyboardEvent) {
  if (event.target instanceof HTMLInputElement || event.target instanceof HTMLSelectElement || loading.value) return;
  if (event.key === 'Delete') confirmDelete();
  if (event.key === 'Escape') {
    menu.value = undefined;
    clipboard.value = undefined;
  }
  if (event.ctrlKey || event.metaKey) {
    switch (event.key.toLowerCase()) {
      case 'a': selection.value = entries.value.map(e => e.id); break;
      case 'c': remember('copy'); break;
      case 'x': remember('move'); break;
      case 'v': paste(); break;
      default: return;
    }
    event.preventDefault();
  }
  if (event.key === 'F2' && single.value && !single.value.dir?.isMaintained) {
    event.preventDefault();
    edit(single.value);
  }
}

watch(linkedId, (id) => {
  if (id) {
    previewPane.value = false;
    selection.value = [];
    locations.value = false;
    details.value = false;
  }
});

onMounted(() => {
  let id: null | string = null;
  try { id = localStorage.getItem(storageKey); } catch { /* 无本地记录 */ }
  void navigate(id ? { place: 'directory', id } : { place: 'all' }, undefined, undefined, true);
});
</script>

<template>
  <section class="explorer" @keydown="keydown" @click="menu = undefined">
    <PreviewModal><FilePreview v-if="preview" :target="preview" /></PreviewModal>
    <CopyModal>
      <p class="mb-4">仅复制当前版本，新文件从 V1 开始，默认不复制标签。</p>
      <CopyForm v-show="copySource?.tags.length" />
      <p v-if="copyError" role="alert">{{ copyError }}</p>
    </CopyModal>
    <div v-if="menu && single" class="context" :style="menu">
      <button :disabled="single.dir?.isMaintained" @click="edit(single)"><Pencil />重命名</button>
      <button :disabled="single.dir?.isMaintained || !sourceId" @click="remember('move')"><Scissors />剪切</button>
      <template v-if="single.file">
        <button @click="inspect(single)"><Info />详细信息</button>
        <button @click="inspect(single, true)"><MapPin />打开所在位置</button>
        <a :href="downloadUrl(single.id)" download><Download :size="17" />下载</a>
        <button @click="remember('copy')"><Copy />复制</button>
        <button @click="remember('link')"><Link2 />添加到其他目录</button>
        <button v-if="sourceId" @click="unlink"><Unlink />从目录移除</button>
      </template>
      <button :disabled="single.dir?.isMaintained || single.dir?.isRuleRoot" @click="confirmDelete()"><Trash2 />删除</button>
    </div>
    <NameModal><NameForm /><p v-if="editorError" role="alert">{{ editorError }}</p></NameModal>
    <header class="heading">
      <Folders :size="22" class="text-primary" />
      <h1>文件资源管理器</h1>
      <RouterLink to="/workspace"><LayoutDashboard />文件工作台</RouterLink>
    </header>
    <div class="shell">
      <aside class="sidebar">
        <h2>快速访问</h2>
        <button v-for="item in shortcuts" :key="item.key" :class="{ active: place === item.key }" @click="navigate({ place: item.key })">
          <component :is="item.icon" />{{ item.title }}
        </button>
        <RouterLink to="/recycle-bin"><Trash2 />回收站</RouterLink>
        <nav aria-label="文件目录">
          <button :class="{ active: place === 'directory' && !parentId }" @click="openDirectory()">
            <ListTree />文件目录
          </button>
          <FolderTree :key="treeRevision" :level="0" :path="path" :open="openDirectory" :drop="drop" />
        </nav>
      </aside>

      <main class="pane">
        <div class="address">
          <button title="后退" :disabled="position <= 0" @click="step(position - 1)"><ChevronLeft /></button>
          <button title="前进" :disabled="position + 1 >= trail.length" @click="step(position + 1)"><ChevronRight /></button>
          <button title="上一级" :disabled="!parentId" @click="openDirectory(path.at(-2)?.id)"><ArrowUp /></button>
          <label>
            <Folder />
            <input v-model="address" aria-label="虚拟路径" placeholder="输入虚拟路径，按回车打开"
              @focus="($event.target as HTMLInputElement).select()" @keydown.esc="address = locationName ?? ''"
              @keydown.enter="navigate({ place: 'directory' }, undefined, address)" />
          </label>
          <FileSearch :key="position" :directory-id="parentId" :unfiled="place === 'unfiled'" @search="applySearch" />
          <button title="刷新" @click="refresh()"><RotateCw :class="{ 'animate-spin': loading }" /></button>
        </div>
        <div class="commands">
          <button class="primary" :disabled="loading" @click="edit()"><FolderPlus />新建文件夹</button>
          <button :disabled="loading" @click="router.push({ path: '/transfers', query: { directoryId: parentId } })"><Upload />上传</button>
          <button v-if="single?.file" @click="router.push({ path: '/transfers', query: { append: single.id } })">追加版本</button>
          <a v-if="single?.file" title="下载" :href="downloadUrl(single.id)" download><Download :size="17" /></a>
          <button v-else disabled title="下载"><Download /></button>
          <button title="剪切" :disabled="!single || !sourceId || single.dir?.isMaintained" @click="remember('move')"><Scissors /></button>
          <button title="复制" :disabled="!single?.file" @click="remember('copy')"><Copy /></button>
          <button title="粘贴" :disabled="!clipboard || !parentId || busy" @click="paste"><ClipboardPaste /></button>
          <button title="添加关联" :disabled="!single?.file" @click="remember('link')"><Link2 /></button>
          <button title="移除手动关联" :disabled="!single?.file || !sourceId" @click="unlink"><Unlink /></button>
          <button title="重命名" :disabled="!single || single.dir?.isMaintained" @click="edit(single)"><Pencil /></button>
          <button title="删除" :disabled="!single || single.dir?.isMaintained || single.dir?.isRuleRoot" @click="confirmDelete()"><Trash2 /></button>
          <button v-if="single?.file && access.accessCodes.includes('File.Qa.Versions')" :disabled="busy || loading"
            @click="router.push({ name: 'FileQa', state: { qaFile: single.id } })">问答版本</button>
          <button title="详细信息" :aria-pressed="details" :disabled="!single?.file"
            @click="previewPane = false; details = !details; locations = false"><Info /></button>
          <button title="预览窗格" :aria-pressed="previewPane" @click="togglePreview"><PanelRight /></button>
          <FileBatch :selected="selected.filter(e => e.file).map(e => e.id)" :items="files.items" :sort="sort"
            :total="files.total" :matching="matching" :disabled="loading || busy || !!error" @finished="refresh" />
          <select v-model="sort" aria-label="文件排序" class="ml-auto" @change="filePage = 1; refresh()">
            <option value="modified">最近修改</option>
            <option value="created">最近上传</option>
            <option value="name">名称升序</option>
            <option value="size">大小降序</option>
          </select>
          <div class="views">
            <button title="详细信息视图" :aria-pressed="view === 'details'" @click="view = 'details'"><Table2 /></button>
            <button title="列表" :aria-pressed="view === 'list'" @click="view = 'list'"><List /></button>
            <button title="大图标" :aria-pressed="view === 'icons'" @click="view = 'icons'"><LayoutGrid /></button>
          </div>
        </div>

        <div v-if="clipboard" class="clipboard">
          {{ clipboard.item.name }} · 请进入目标文件夹，粘贴以{{ { copy: '创建副本', link: '添加关联', move: '移动' }[clipboard.action] }}
          <button title="清空剪贴板" @click="clipboard = undefined"><X /></button>
        </div>
        <div v-if="error" role="alert" class="empty">{{ error }}<button class="text-primary" @click="refresh()">重试读取</button></div>
        <div v-else-if="loading" class="empty">正在读取…</div>
        <div v-else-if="!entries.length" class="empty"><Folder :size="48" />暂无内容</div>
        <div v-else class="viewport">
          <div :class="view" role="listbox" :aria-label="locationName" aria-multiselectable="true">
            <div v-if="view === 'details'" class="columns">
              <span>名称</span><span>修改日期</span><span>类型</span><span>大小</span><span>版本</span><span>标签</span>
            </div>
            <div v-for="item in entries" :key="item.id" role="option" class="entry" tabindex="0"
              :aria-selected="selection.includes(item.id)" @click="select(item, $event)"
              :draggable="!item.dir?.isMaintained" @dragstart="startDrag(item, $event)" @dragend="dragged = undefined"
              @dragover.prevent @drop.prevent="item.dir && drop(item.id)" @contextmenu.prevent="contextMenu(item, $event)"
              @dblclick="item.file ? openPreview(item.file) : inspect(item)">
              <span class="filename">
                <Folder v-if="item.dir" color="#e5a329" fill="#ffd576" />
                <FileThumbnail v-else-if="item.file" :file="item.file" :large="view === 'icons'" />
                <span :title="item.name" class="truncate">{{ item.name }}</span>
              </span>
              <template v-if="view === 'details'">
                <span>{{ item.file ? timeText(item.file.modifiedAt) : '—' }}</span>
                <span>{{ item.file ? item.file.extension.slice(1).toUpperCase() || '文件' : '文件夹' }}</span>
                <span>{{ item.file ? sizeText(item.file.size) : '—' }}</span>
                <span>{{ item.file ? 'V' + item.file.version : '—' }}</span>
                <span class="truncate">
                  <small v-for="tag in item.file?.tags" :key="tag.tagId + tag.value">{{ tag.name }}{{ tag.value ? ' · ' + tag.value : '' }}</small>
                </span>
              </template>
            </div>
          </div>
        </div>

        <footer v-if="!error && !loading">
          共 {{ folders.total + files.total }} 项 · 已选 {{ selected.length }} 项
          <span v-if="folders.total > 20">目录</span>
          <Pagination v-if="folders.total > 20" v-model:current="folderPage" simple :total="folders.total" :page-size="20" @change="refresh()" />
          <span v-if="files.total > 20">文件</span>
          <Pagination v-if="files.total > 20" v-model:current="filePage" simple :total="files.total" :page-size="20" @change="refresh()" />
        </footer>
      </main>
      <aside v-if="previewPane" class="preview-pane" aria-label="文件预览">
        <header>
          <strong class="truncate">{{ single?.file?.fileName ?? '文件预览' }}</strong>
          <button title="关闭预览" @click="togglePreview"><X /></button>
        </header>
        <FilePreview v-if="single?.file && !preview" :target="single.file" />
        <p v-else-if="!single?.file">选择一个文件以预览</p>
      </aside>
      <FileDetails v-else-if="linkedId || (details && single?.file)" :file-id="linkedId || single!.id" :locations="locations"
        @preview="openPreview" @close="closeDetails" @open="openDirectory" @restored="closeDetails(); refresh()" />
    </div>
  </section>
</template>

<style scoped src="./explorer.css"></style>
