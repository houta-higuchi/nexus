import { nextTick, useTemplateRef, watch } from 'vue';
import { useViewport } from '../stores/viewport';

export function useReadingPosition() {
  const feed = useTemplateRef<HTMLElement>('feed');
  const viewport = useViewport();
  // 没有锚点时跟随末尾。记录消息和相对偏移，前台复核后 DOM 会重建。
  let anchor: { id: string; offset: number } | undefined;
  let restoredTop = 0;

  function rememberPosition() {
    const box = feed.value;
    if (!box || box.scrollTop === restoredTop) return;
    restoredTop = box.scrollTop;
    if (box.scrollHeight - box.clientHeight - box.scrollTop <= 2) {
      anchor = undefined;
      return;
    }
    const top = box.getBoundingClientRect().top;
    const message = Array.from(box.querySelectorAll('article > [id]'))
      .find(item => item.getBoundingClientRect().bottom > top);
    if (message) anchor = { id: message.id, offset: message.getBoundingClientRect().top - top };
  }

  function restorePosition() {
    const box = feed.value;
    if (!box) return;
    const message = anchor && document.getElementById(anchor.id);
    if (anchor && message) {
      const rect = message.getBoundingClientRect();
      const offset = Math.max(32 - rect.height, anchor.offset);
      box.scrollTop += rect.top - box.getBoundingClientRect().top - offset;
    } else {
      box.scrollTop = box.scrollHeight;
    }
    restoredTop = box.scrollTop;
  }

  function readFrom(runId?: string) {
    anchor = runId ? { id: 'message-' + runId, offset: 0 } : undefined;
    void nextTick(restorePosition);
  }

  watch(() => [viewport.width, viewport.height], restorePosition, { flush: 'post' });
  return { readFrom, rememberPosition, restorePosition, following: () => !anchor };
}
