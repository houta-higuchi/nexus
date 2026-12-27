<script lang="ts">
import MarkdownIt from 'markdown-it';

// 仅允许排版。模型返回的 HTML、链接和图片均不得成为活动内容。
const parser = new MarkdownIt({ html: false, linkify: false })
  .disable(['image', 'link', 'autolink', 'reference']);
</script>

<script setup lang="ts">
import { computed, ref } from 'vue';
import { showToast } from 'vant';
import 'vant/es/toast/style';
import { useViewport } from '../stores/viewport';
import type { Turn } from '../api';
import CitationButton from '../CitationButton.vue';

const props = defineProps<{ turn: Turn }>();
const emit = defineEmits<{ unavailable: [] }>();
const viewport = useViewport();
const reply = ref<HTMLElement>();
const copying = ref(false);

async function copy() {
  if (copying.value || !reply.value) return;
  copying.value = true;
  try {
    await navigator.clipboard.writeText(reply.value.innerText);
    if (reply.value) showToast('已复制');
  } catch {
    if (reply.value) showToast('无法复制，请长按选择文字。');
  } finally {
    copying.value = false;
  }
}

const kinds = { fact: '事实', inference: '推断', gap: '缺证' };
type Segment = Turn['segments'][number];

// SSE 可能恰好从代码围栏或表格中间断开。连续文本合并解析，核验段落保留原文与引用。
const blocks = computed(() => {
  const result: Array<{ segments: Segment[]; html?: string }> = [];
  let text: Segment[] = [];
  function flush() {
    if (!text.length) return;
    const tokens = parser.parse(text.map(segment => segment.text).join(''), {});
    const plain = tokens.length === 3 && tokens[0].type === 'paragraph_open'
      && tokens[1].children?.every(child => ['text', 'softbreak'].includes(child.type));
    result.push({ segments: text, html: plain ? undefined : parser.renderer.render(tokens, parser.options, {}) });
    text = [];
  }
  for (const segment of props.turn.segments) {
    if (!segment.kind && !segment.citations?.length) text.push(segment);
    else {
      flush();
      result.push({ segments: [segment] });
    }
  }
  flush();
  return result;
});
</script>

<template>
  <div ref="reply" class="reply" :class="{ running: turn.state === 'Running' }">
    <template v-for="(block, i) in blocks" :key="i">
      <div v-if="block.html" data-segment class="markdown" v-html="block.html"></div>
      <template v-else>
        <span v-for="(segment, index) in block.segments" :key="index" data-segment :class="{ claim: segment.kind }">
          <small v-if="segment.kind">{{ kinds[segment.kind] }} · </small>{{ segment.text }}<CitationButton
            v-for="citation in segment.citations" :key="citation.evidenceId" :run-id="turn.runId" :citation="citation" @unavailable="emit('unavailable')" />
        </span>
      </template>
    </template>
  </div>
  <span v-if="viewport.mobile && turn.state === 'Completed' && turn.outputMessageId" class="actions">
    <button :disabled="copying" @click="copy">复制</button>
  </span>
</template>

<style>
.markdown { white-space: normal }
.markdown :is(h1,h2,h3,h4) { font-size: 1.16em; margin: .8em 0 .25em }
.markdown p { white-space: pre-wrap; margin: .5em 0 }
.markdown strong { color: inherit }
.markdown code { font-size: .92em; background: var(--side); padding: 2px 4px; border-radius: 4px }
.markdown pre, .markdown table { display: block; overflow-x: auto; white-space: pre; overscroll-behavior-inline: contain }
.markdown pre { background: var(--side); border-radius: 12px; padding: 14px; line-height: 1.5 }
.markdown pre code { padding: 0 }
.markdown table { border-collapse: collapse; font-size: .92em }
.markdown :is(th,td) { border: 1px solid var(--line); padding: 6px 12px }
.markdown th { background: var(--side) }
.markdown blockquote { border-left: 3px solid var(--accent); padding-left: 12px; color: var(--muted); margin: 12px 0 }
</style>
