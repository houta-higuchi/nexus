import type { Run } from './run.js';

export interface LibraryEntry {
  conversationId: string;
  runs: Map<string, Run>;
  updatedAt: number;
  title?: string;
  pinned?: boolean;
  archived?: boolean;
}

type SearchTurn = Pick<Run, 'text' | 'outputMessageId' | 'parentMessageId'> &
  { runId: string; effectiveText?: string; segments: { text: string }[] };

function match(turns: SearchTurn[], keyword: string) {
  for (const run of turns.toReversed()) {
    for (const text of [run.effectiveText ?? run.text, run.segments.map(part => part.text).join('')]) {
      const index = text.toLowerCase().indexOf(keyword);
      if (index < 0) continue;
      // 命中祖先时，选择包含这条消息的最新分支末端。
      let leaf = run;
      const descendants = new Set([run.outputMessageId]);
      for (const candidate of turns) {
        if (!candidate.parentMessageId || !descendants.has(candidate.parentMessageId)) continue;
        descendants.add(candidate.outputMessageId);
        leaf = candidate;
      }
      const snippet = text.slice(Math.max(0, index - 24), index + keyword.length + 24);
      return { snippet, branch: leaf.runId };
    }
  }
}

export function summarize(entry: LibraryEntry, keyword: string) {
  return summarizeTurns(entry, [...entry.runs.values()].map(run => ({
    runId: run.ref.runId, outputMessageId: run.outputMessageId, parentMessageId: run.parentMessageId,
    text: run.text, effectiveText: run.effectiveText, segments: keyword ? run.snapshot().segments : [],
  })), keyword);
}

export function summarizeTurns(entry: Omit<LibraryEntry, 'runs'>, turns: SearchTurn[], keyword: string) {
  const first = turns[0]?.text.trim().replace(/\s+/g, ' ') ?? '新会话';
  const title = entry.title ?? Array.from(first).slice(0, 40).join('');
  const hit = keyword && match(turns, keyword);
  if (keyword && !hit && !title.toLowerCase().includes(keyword)) return;
  const { conversationId, updatedAt, pinned = false, archived = false } = entry;
  return { conversationId, title, updatedAt, pinned, archived, ...hit };
}
