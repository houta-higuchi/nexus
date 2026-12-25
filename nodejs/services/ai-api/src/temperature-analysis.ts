import { ChatError, createTemperatureAnalyses, type Calculation, type CalculationOutput, type Principal } from '@nexus/assistant-core';
import { dailyTemperatures, type TemperatureSource } from '@nexus/knowledge-core';
import { createToolCatalog, executePython, type AnalysisRunner } from '@nexus/tool-core';

type Request = { principal: Principal; renew(): Promise<Principal | null> };

async function invoke(runner: AnalysisRunner, subjectId: string, task: Calculation, signal: AbortSignal) {
  const { handle, rows, code, version } = task;
  const tool = executePython(async (id, invocation) =>
    id === handle && invocation.subjectId === subjectId && await task.authorized() ? { rows, version } : null, runner);
  const catalog = createToolCatalog();
  const grant = { subjectId, tenantId: 'lab', assistantId: 'research', maxRisk: 2 as const };
  catalog.deploy(tool, runner.healthy);
  catalog.configure(tool.definition, [grant]);
  const run = catalog.beginRun({
    ...grant, runId: handle, maxCalls: 1,
    scope: () => ({ permissions: ['analysis.execute'], resources: [handle] }),
  });
  const result = await run.invoke(tool.definition, { handle, code }, handle, signal);
  if (result.status === 'failed' && result.code === 'denied') throw new ChatError(403);
  if (result.status !== 'success') throw new ChatError(503);
  // executePython 已按输出 Schema 校验，镜像和代码指纹由受信侧附加。
  return result.data as CalculationOutput;
}

export function temperatureAnalysis(
  statistics?: (sub: string, id: string) => TemperatureSource | undefined, runner?: AnalysisRunner,
) {
  const store = createTemperatureAnalyses();
  return async (request: Request, baseId: string, operation: { body: unknown } | { id: string; chart?: boolean }): Promise<object> => {
    try {
      const { sub } = request.principal;
      const source = statistics?.(sub, baseId);
      if (!source || !runner) throw new ChatError(403);
      const signal = AbortSignal.timeout(120_000);
      const access = { sub, baseId, renew: request.renew, signal, now: () => source.now(), allows: source.allows.bind(source) };
      if ('id' in operation) return await store.read(access, operation.id, operation.chart);
      return await store.submit(access, operation.body,
        (query, renew) => dailyTemperatures(source, query, signal, renew),
        task => invoke(runner, sub, task, signal));
    } catch (error) {
      if (error instanceof ChatError) throw error;
      throw new ChatError(error instanceof RangeError ? 400 : 503);
    }
  };
}
