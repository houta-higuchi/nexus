import { computed, ref, type Ref } from 'vue';
import type { Turn } from './api';

export function useBranches(turns: Ref<Turn[]>) {
  const selected = ref('');
  const editing = ref<Turn>();
  const leaves = computed(() => {
    const parents = new Set(turns.value.map(turn => turn.parentMessageId));
    return turns.value.filter(turn => !turn.outputMessageId || !parents.has(turn.outputMessageId));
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
  function select(turn?: Turn) {
    editing.value = undefined;
    selected.value = turn?.runId ?? '';
    const url = new URL(location.href);
    if (turn) url.searchParams.set('branch', turn.runId);
    else url.searchParams.delete('branch');
    history.replaceState(null, '', url);
  }
  return { selected, editing, leaves, visible, branchFor, select };
}
