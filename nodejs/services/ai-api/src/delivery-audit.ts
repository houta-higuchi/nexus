import type { FastifyReply } from 'fastify';
import type { ScopeTrace } from '@nexus/file-access';

type Delivery = ScopeTrace & {
  correlationId: string; operation: string; status: number;
  result: 'complete' | 'partial' | 'failed' | 'denied' | 'disconnected';
};
export type AuditSink = (event: Readonly<Delivery>) => void | Promise<void>;

export function deliveryAudit(sink: AuditSink) {
  if (typeof sink !== 'function') throw Error('缺少交付审计接收端');
  const traces = new WeakMap<FastifyReply, ScopeTrace & { partial?: boolean }>();
  let available = true;
  return {
    start(reply: FastifyReply, operation: string) {
      const trace: ScopeTrace & { partial?: boolean } = {};
      traces.set(reply, trace);
      async function record(disconnected: boolean) {
        const status = reply.statusCode;
        const result = disconnected ? 'disconnected' : status >= 500 ? 'failed' : status >= 400 ? 'denied' :
          trace.partial ? 'partial' : 'complete';
        const { actorId, decisionId, callId, versionId, manifestId } = trace;
        try {
          await sink({
            operation, correlationId: reply.request.id, status, result,
            ...(actorId && { actorId }), ...(decisionId && { decisionId }), ...(callId && { callId }),
            ...(versionId && { versionId }), ...(manifestId && { manifestId }),
          });
        } catch {
          // The response is terminal. Block further business requests until the sink is repaired and the site restarted.
          available = false;
        }
      }
      reply.raw.once('finish', () => { void record(false); });
      reply.raw.once('close', () => { if (!reply.raw.writableFinished) void record(true); });
      return available;
    },
    trace: (reply: FastifyReply) => traces.get(reply)!,
  };
}
