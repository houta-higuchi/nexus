import { ChatError, type Measurements, type SkillDirectory } from '@nexus/assistant-core';
import { SkillError, type SkillReleases } from '@nexus/skill-core';
import type { createToolCatalog, RunContext, ToolResult } from '@nexus/tool-core';
import type { ChatTools } from './chat-model.js';

export interface SkillCatalog {
  skills: SkillReleases;
  catalog: ReturnType<typeof createToolCatalog>;
  context(subjectId: string, assistantId: string): Pick<RunContext, 'tenantId' | 'maxCalls' | 'scope'>;
}

export function catalogSkills({ skills, catalog, context }: SkillCatalog, fallback?: ChatTools) {
  function run(subjectId: string, assistantId: string, runId: string) {
    return catalog.beginRun({ ...context(subjectId, assistantId), subjectId, assistantId, runId });
  }

  const directory: SkillDirectory = {
    list(sub, id) {
      return skills.list(id, run(sub, id, 'directory').discover());
    },
    load(sub, id, text, name) {
      const current = () => run(sub, id, 'verify').discover();
      function check<T>(load: () => T): T {
        try { return load(); }
        catch (error) {
          if (error instanceof SkillError) throw new ChatError(403);
          throw error;
        }
      }
      const selection = check(() => skills.compose(id, current(), text, name));
      if (!selection) return;
      return {
        ...selection,
        verify(devices, accessOnly) {
          const scope = context(sub, id).scope();
          if (devices.some(device => !scope?.resources.includes(device))) throw new ChatError(403);
          check(() => selection.verify(current(), accessOnly));
        },
      };
    },
  };

  const tools: ChatTools = (question, record) => {
    if (!question.skill) return fallback?.(question, record) ?? [];
    const execution = run(question.userId, question.assistantId, question.runId);
    const { tools, verify } = question.skill;
    return () => execution.discover().filter(tool =>
      tools.some(ref => ref.name === tool.name && ref.version === tool.version)
    ).map(tool => ({
      ...tool,
      readOnly: tool.name === 'device_query' && tool.version === '1',
      async execute(input, id, signal) {
        const text = await tool.execute(input, id, signal);
        const result: ToolResult = JSON.parse(text);
        if (result.status === 'failed') record('本次查询未成功，请核对范围及权限。');
        else if (tool.name === 'device_query') {
          const { code, from, to, records } = result.data as Pick<Measurements, 'records' | 'from' | 'to'> & { code: string };
          verify([code]);
          if (!records.length) record('指定时段没有可核验的实测记录。');
          else {
            const source = question.evidence.registerMeasurements(id, {
              deviceId: code, from, to, records, excerpt: result.summary,
            });
            record(source.excerpt, source.evidenceId);
          }
        }
        return text;
      },
    }));
  };
  tools.begin = question => run(question.userId, question.assistantId, question.runId);
  return { directory, tools };
}
