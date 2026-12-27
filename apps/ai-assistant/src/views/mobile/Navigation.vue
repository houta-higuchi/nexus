<script setup lang="ts">
import { Popup as VanPopup } from 'vant';
import 'vant/es/popup/style';
import type { Assistant } from '../../api';
import AssistantPicker from './AssistantPicker.vue';

defineProps<{ assistant?: Assistant; assistants: Assistant[]; disabled: boolean }>();
const emit = defineEmits<{ choose: [id: string]; create: [] }>();
const open = defineModel<boolean>({ required: true });
</script>

<template>
  <header class="mobile-bar">
    <button aria-label="打开菜单" aria-haspopup="dialog" @click="open = true">
      <svg width="24" height="24" viewBox="0 0 24 24" aria-hidden="true">
        <path d="M3 6h18M3 12h13M3 18h18" />
      </svg>
    </button>
    <AssistantPicker :assistant="assistant" :assistants="assistants" :disabled="disabled" @choose="emit('choose', $event)" />
    <button aria-label="新建会话" :disabled="disabled || !assistant" @click="emit('create')">
      <svg width="24" height="24" viewBox="0 0 24 24" aria-hidden="true">
        <path d="M4 17V7q0-3 3-3h10q3 0 3 3v9q0 3-3 3h-6l-7 3zm8-9v7m-3.5-3.5h7" />
      </svg>
    </button>
  </header>
  <VanPopup v-model:show="open" position="left" aria-label="会话菜单" class="drawer" @keydown.esc="open = false">
    <aside>
      <button class="close" aria-label="关闭菜单" @click="open = false">
        <svg width="20" height="20" viewBox="0 0 20 20" aria-hidden="true">
          <path d="m4 4 12 12M4 16 16 4" />
        </svg>
      </button>
      <slot />
    </aside>
  </VanPopup>
</template>

<style scoped>
.mobile-bar { display: grid; grid-template-columns: 44px minmax(0,1fr) 44px; padding: 6px 10px; border: 0 }
.mobile-bar > button:not(.picker), .close { display: grid; place-items: center; padding: 0; width: 44px; height: 44px; color: var(--ink) }
svg { fill: none; stroke: currentColor; stroke-width: 1.75; stroke-linecap: round; stroke-linejoin: round }
.drawer { width: min(86%, 356px); height: 100%; background: var(--side); border-radius: 0 20px 20px 0 }
aside { min-height: 100%; border: 0; padding: calc(env(safe-area-inset-top) + 18px) 18px calc(env(safe-area-inset-bottom) + 14px) }
.close { position: absolute; top: calc(env(safe-area-inset-top) + 14px); right: 10px }
</style>
