<script setup lang="ts">
import { ref } from 'vue';
import { Popup as VanPopup } from 'vant';
import 'vant/es/popup/style';
import type { Assistant, Scope } from '../../api';

defineProps<{ files: { label: string; scope: Scope }[]; bases: Assistant['knowledgeBases'] }>();
const selected = defineModel<string[]>('selected', { required: true });
const choice = defineModel<Scope | 'all' | 'custom'>({ required: true });
const open = ref(false);
</script>

<template>
  <button class="add" type="button" aria-label="选择资料" aria-haspopup="dialog" @click="open = true">
    <svg width="26" height="26" viewBox="0 0 24 24" aria-hidden="true">
      <path d="M12 5v14M5 12h14" stroke="currentColor" stroke-width="2" stroke-linecap="round" />
    </svg>
  </button>
  <VanPopup v-model:show="open" position="bottom" round safe-area-inset-bottom
    aria-label="选择资料" class="sources" @keydown.esc="open = false">
    <div class="title">
      <b>选择资料</b>
      <button type="button" @click="open = false">完成</button>
    </div>
    <label><input v-model="choice" type="radio" :value="{ mode: 'auto' }">自动</label>
    <template v-if="bases?.length">
      <label><input v-model="choice" type="radio" value="all">全局（获准知识库）</label>
      <label><input v-model="choice" type="radio" value="custom">指定知识库</label>
      <div v-if="choice === 'custom' || choice === 'all'" role="group" aria-label="获准知识库">
        <label v-for="base in bases" :key="base.id">
          <input v-model="selected" type="checkbox" :value="base.id">{{ base.name }}
        </label>
      </div>
    </template>
    <small>仅选中资料 · 合成文件</small>
    <label v-for="item in files" :key="item.label">
      <input v-model="choice" type="radio" :value="item.scope">{{ item.label }}
    </label>
  </VanPopup>
</template>

<style scoped>
.add { width: 44px; height: 44px; display: grid; place-items: center; border-radius: 50%; padding: 0; background: var(--soft); color: var(--accent) }
.sources { background: var(--surface); max-height: 78dvh; padding-inline: 20px }
.title, label { display: flex; align-items: center; min-height: 46px; gap: 10px; overflow-wrap: anywhere }
.title { justify-content: space-between; background: var(--surface); position: sticky; top: 0; padding-top: 6px; font-size: 17px }
.title button { color: var(--accent); font-weight: 600 }
[role=group] { padding-inline: 14px; border-radius: 14px; background: var(--side) }
small { display: block; padding-top: 12px; border-top: 1px solid var(--line); margin-top: 6px }
input { width: 18px; height: 18px; flex-shrink: 0 }
</style>
