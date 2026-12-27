<script setup lang="ts">
import { progress, type Turn } from './api';

defineProps<{ turn: Turn }>();
</script>

<template>
  <details v-if="turn.state === 'Running'" aria-label="任务进度">
    <summary><small role="status">正在回答</small></summary>
    <small v-if="turn.additions?.length">已收到 {{ turn.additions.length }} 条补充条件</small>
    <small v-else>问题已提交，等待回答完成</small>
  </details>
  <details v-else-if="turn.state === 'WaitingForTask'" aria-label="任务进度">
    <summary><small role="status">{{ progress(turn) }}</small></summary>
    <small v-if="turn.stage === 'parse'">资料解析中，完成后将继续回答</small>
    <small v-else-if="turn.stage === 'index'">正在为资料建立索引，完成后将继续回答</small>
    <small v-else>正在核对本次读取的结果</small>
  </details>
  <small v-else-if="progress(turn)" role="status">{{ progress(turn) }}</small>
  <small v-else-if="turn.state === 'Cancelled'">任务已停止</small>
</template>

<style scoped>
details { margin-block: 6px; border-radius: 10px; background: var(--side); padding: 0 12px 8px }
details:not([open]) { padding-bottom: 0 }
summary { line-height: 2; cursor: pointer; padding-block: 6px; color: var(--accent) }
summary small { color: inherit }
</style>
