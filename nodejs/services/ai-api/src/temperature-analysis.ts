import { randomUUID } from 'node:crypto';
import { ChatError, createTemperatureAnalyses, type Calculation, type CalculationOutput, type Principal } from '@nexus/assistant-core';
import { dailyTemperatures, type TemperatureSource } from '@nexus/knowledge-core';
import { createToolCatalog, executePython, type AnalysisRunner } from '@nexus/tool-core';

type Request = { principal: Principal; renew(): Promise<Principal | null> };

function beginAnalysis(runner: AnalysisRunner, subjectId: string, signal: AbortSignal, maxCalls: number) {
  const tasks = new Map<string, Calculation>();
  const tool = executePython(async (id, invocation) => {
    const task = tasks.get(id);
    return task && invocation.subjectId === subjectId && await task.authorized()
      ? { rows: task.rows, version: task.version } : null;
  }, runner);
  const catalog = createToolCatalog();
  const grant = { subjectId, tenantId: 'lab', assistantId: 'research', maxRisk: 2 as const };
  catalog.deploy(tool, runner.healthy);
  catalog.configure(tool.definition, [grant]);
  const run = catalog.beginRun({
    ...grant, runId: randomUUID(), maxCalls,
    scope: () => ({ permissions: ['analysis.execute'], resources: [...tasks.keys()] }),
  });
  return async (task: Calculation) => {
    const { handle, code } = task;
    tasks.set(handle, task);
    try {
      const result = await run.invoke(tool.definition, { handle, code }, randomUUID(), signal);
      if (result.status === 'failed') {
        if (result.code === 'denied') throw new ChatError(403);
        if (result.code === 'syntax_error' || result.code === 'type_error') return result.code;
      }
      if (result.status !== 'success') throw new ChatError(503);
      // executePython 已按输出 Schema 校验，镜像和代码指纹由受信侧附加。
      return result.data as CalculationOutput;
    } finally {
      tasks.delete(handle);
    }
  };
}

export function temperatureAnalysis(
  store: ReturnType<typeof createTemperatureAnalyses>,
  statistics?: (sub: string, id: string) => TemperatureSource | undefined, runner?: AnalysisRunner,
) {
  return async (request: Request, baseId: string, operation: { body: unknown } | { id: string; chart?: boolean }): Promise<object> => {
    try {
      const { sub } = request.principal;
      const source = statistics?.(sub, baseId);
      if (!source || !runner) throw new ChatError(403);
      const signal = AbortSignal.timeout(120_000);
      const access = { sub, baseId, renew: request.renew, signal, now: () => source.now(), allows: source.allows.bind(source) };
      if ('id' in operation) return await store.read(access, operation.id, operation.chart);
      if (!runner.healthy()) throw new ChatError(503);
      return await store.submit({ ...access, image: runner.image }, operation.body,
        (query, renew) => dailyTemperatures(source, query, signal, renew),
        beginAnalysis(runner, sub, signal, store.maxCalls));
    } catch (error) {
      if (error instanceof ChatError) throw error;
      throw new ChatError(error instanceof RangeError ? 400 : 503);
    }
  };
}
