import type { AssistantRelease, Draft, Mode } from '../../../assistants';

export function fields(row?: AssistantRelease) {
  const data = row?.draft ?? (row?.active ? row.versions[row.active - 1] : row?.versions.at(-1));
  const choices: Mode[] = data?.models.map(mode => typeof mode === 'string' ? mode : mode.model) ?? ['auto', 'fast'];
  return {
    id: row?.assistantId ?? '', name: data?.name ?? '', prompt: data?.prompt ?? '',
    audience: data?.audience ?? 'all', choices,
  };
}

export type Fields = ReturnType<typeof fields>;

export function draft({ name, prompt, audience, choices }: Fields): Draft {
  return { name, prompt, audience, models: choices.map(mode => mode === 'sample-pro' ? { model: mode } : mode) };
}

export function valid({ id, name, prompt }: Fields, selected: AssistantRelease | undefined, rows: AssistantRelease[]) {
  return /^[a-z][a-z0-9-]{0,31}$/.test(id) && name.trim() && prompt.trim()
    && (selected || !rows.some(row => row.assistantId === id));
}
