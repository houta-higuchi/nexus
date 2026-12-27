import type { FastifyReply } from 'fastify';
import type { ScopeTrace } from '@nexus/file-access';

type Delivery = ScopeTrace & {
  correlationId: string; operation: string; status: number;
  result: 'complete' | 'partial' | 'failed' | 'denied' | 'disconnected';
};
export type AuditSink = (event: Readonly<Delivery>) => void;

export function deliveryAudit(operation: string, sink: AuditSink = event => console.error(JSON.stringify(event))) {
  const traces = new WeakMap<FastifyReply, ScopeTrace & { partial?: boolean }>();
  return {
    start(reply: FastifyReply) {
      const trace: ScopeTrace & { partial?: boolean } = {};
      traces.set(reply, trace);
      function record(disconnected: boolean) {
        const status = reply.statusCode;
        const result = disconnected ? 'disconnected' : status >= 500 ? 'failed' : status >= 400 ? 'denied' :
          trace.partial ? 'partial' : 'complete';
        const { partial, ...ids } = trace;
        sink({ operation, correlationId: reply.request.id, status, result, ...ids });
      }
      reply.raw.once('finish', () => record(false));
      reply.raw.once('close', () => { if (!reply.raw.writableFinished) record(true); });
    },
    trace: (reply: FastifyReply) => traces.get(reply)!,
  };
}
