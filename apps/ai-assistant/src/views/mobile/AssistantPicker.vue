<script setup lang="ts">
import { ref } from 'vue';
import { Popup as VanPopup } from 'vant';
import 'vant/es/popup/style';
import type { Assistant } from '../../api';

defineProps<{ assistant?: Assistant; assistants: Assistant[]; disabled: boolean }>();
const emit = defineEmits<{ choose: [id: string] }>();
const open = ref(false);
</script>

<template>
  <button class="picker" :disabled="disabled || !assistants.length" aria-haspopup="dialog"
    :aria-label="'切换助手，' + (assistant?.name || '请选择助手')" @click="open = true">
    <span>{{ assistant?.name || '请选择助手' }}</span>
    <svg width="16" height="16" viewBox="0 0 16 16" fill="none" aria-hidden="true">
      <path d="m4 6 4 4 4-4" stroke="currentColor" stroke-width="1.75" stroke-linecap="round"/>
    </svg>
  </button>
  <VanPopup v-model:show="open" position="bottom" round safe-area-inset-bottom aria-label="选择助手" class="options">
    <b>选择助手</b>
    <small>切换后将开始新会话</small>
    <button v-for="item in assistants" :key="item.assistantId" :disabled="disabled"
      :aria-pressed="item.assistantId === assistant?.assistantId"
      @click="open = false; emit('choose', item.assistantId)">
      {{ item.name }}
      <svg v-if="item.assistantId === assistant?.assistantId" width="20" height="20" viewBox="0 0 20 20" aria-hidden="true">
        <path d="m3 10 5 5 9-10" stroke="currentColor" fill="none" stroke-width="2"/>
      </svg>
    </button>
    <button @click="open = false">取消</button>
  </VanPopup>
</template>

<style scoped>
.picker { display: flex; align-items: center; gap: 6px; margin: auto; min-width: 0; font-size: 17px; font-weight: 600; color: var(--ink); height: 44px }
.picker span { overflow: hidden; white-space: nowrap; text-overflow: ellipsis }
.options { background: var(--surface); padding-inline: 18px; max-height: 78dvh; text-align: center }
.options b { display: block; margin-top: 18px; font-size: 17px }
.options small { display: block; margin: 2px 0 18px }
.options button { display: flex; width: 100%; align-items: center; justify-content: space-between; margin: 0 0 6px; padding: 12px; overflow-wrap: anywhere }
.options button[aria-pressed=true] { color: var(--accent); background: var(--soft); font-weight: 600 }
.options button:last-child { justify-content: center; border-top: 1px solid var(--line); border-radius: 0; color: var(--muted) }
</style>
