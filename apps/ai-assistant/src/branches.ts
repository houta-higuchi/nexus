import { computed, ref, type Ref } from 'vue';
import { useRouter } from 'vue-router';
import type { Turn } from './api';

export function useBranches(turns: Ref<Turn[]>, conversationId: Ref<string>, fileChat: Ref<boolean>) {
  const router = useRouter();
  const selected = ref('');
  const editing = ref<Turn>();
  const leaves = computed(() => {
    const parents = new Set(turns.value.map(turn => turn.parentMessageId));
    // 跨端追问会让草稿所在的末条消息变成祖先，保留它作为可选的分支终点。
    return turns.value.filter(turn => turn.runId === selected.value ||
      !turn.outputMessageId || !parents.has(turn.outputMessageId));
  });
  function pathTo(turn?: Turn) {
    const path: Turn[] = [];
    while (turn) {
      path.unshift(turn);
      const id = turn.parentMessageId;
      turn = id ? turns.value.find(item => item.outputMessageId === id) : undefined;
    }
    return path;
  }
  function branchFor(runId: string | null) {
    return leaves.value.findLast(leaf => pathTo(leaf).some(item => item.runId === runId));
  }
  const visible = computed(() =>
    pathTo(leaves.value.find(item => item.runId === selected.value) ?? leaves.value.at(-1)));
  function locate(branch?: string) {
    const key = fileChat.value ? 'fileConversation' : 'conversation';
    return router.replace({ query: { [key]: conversationId.value || undefined, branch } });
  }
  function select(turn?: Turn, anchor = turn?.runId) {
    editing.value = undefined;
    selected.value = turn?.runId ?? '';
    void locate(anchor);
  }
  return { selected, editing, leaves, visible, branchFor, locate, select };
}
