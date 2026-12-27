import { randomUUID } from 'node:crypto';
import { controlledStatistics, StatisticsExpired, StatisticsHidden, type ResolveStatistics } from '@nexus/knowledge-core';
import { syntheticTemperature } from '@nexus/tool-core';
import { Module } from '@nestjs/common';
import { NestFactory } from '@nestjs/core';
import { FastifyAdapter, type NestFastifyApplication } from '@nestjs/platform-fastify';
import type { FastifyInstance, FastifyReply, FastifyRequest } from 'fastify';
import { statisticsSite, ScopeError, type ScopeConfig, type ScopeService } from '@nexus/file-access';

const codes = { 400: 'Request', 401: 'Subject', 403: 'Operation', 404: 'NotFound', 409: 'Conflict', 503: 'Unavailable' };
function reject(reply: FastifyReply, error: unknown) {
  const status = error instanceof StatisticsExpired ? 409 : error instanceof StatisticsHidden ? 404 :
    error instanceof ScopeError && error.status !== 422 ? error.status : 503;
  return reply.code(status).send({ code: codes[status], correlationId: randomUUID() });
}
const entry = 'Statistics.Temperature';
function credential(request: FastifyRequest) {
  const { headers } = request;
  if (headers.cookie !== undefined || request.raw.headersDistinct.authorization?.length !== 1) throw new ScopeError(401);
  if (Object.keys(headers).some(key => key.startsWith('x-nexus-') &&
    key !== 'x-nexus-csrf' && key !== 'x-nexus-operation') ||
    headers['x-nexus-operation'] !== undefined && headers['x-nexus-operation'] !== entry) throw new ScopeError(400);
  const token = /^Bearer ([!-~]+)$/i.exec(headers.authorization ?? '')?.[1];
  if (!token || token.includes(',')) throw new ScopeError(401);
  return token;
}

@Module({})
class StatisticsModule {}

type Options = {
  config: ScopeConfig; site: string; online: ScopeService; https?: { key: Buffer; cert: Buffer };
  resolve: ResolveStatistics;
};

export async function createStatisticsApp(options: Options, send: (request: Request) => Promise<Response> = fetch) {
  const site = statisticsSite(options.config, options.site, options.online, send);
  const adapter = new FastifyAdapter({ bodyLimit: 1, ...(options.https && { https: options.https }) });
  const app = await NestFactory.create<NestFastifyApplication>(StatisticsModule, adapter,
    { logger: false, abortOnError: false, bodyParser: false });
  const http: FastifyInstance = adapter.getInstance();
  http.post<{ Params: { baseId: string } }>('/api/ai/statistics/knowledge-bases/:baseId/temperature', {
    async onRequest(request, reply) {
      reply.header('cache-control', 'no-store');
      if (request.headers['transfer-encoding'] || (request.headers['content-length'] ?? '0') !== '0' ||
          request.url !== '/api/ai/statistics/knowledge-bases/' + request.params.baseId + '/temperature' ||
          !/^[A-Za-z0-9_-]{1,128}$/.test(request.params.baseId)) {
        return reject(reply, new ScopeError(400));
      }
      // 空正文没有媒体类型。避免空 JSON 在 Fastify 的解析阶段提前生成另一种错误结构。
      delete request.headers['content-type'];
    },
  }, async (request, reply) => {
    const disconnect = new AbortController();
    reply.raw.once('close', () => disconnect.abort());
    const signal = AbortSignal.any([disconnect.signal, AbortSignal.timeout(15 * 60_000)]);
    try {
      const token = credential(request);
      const result = await controlledStatistics(request.params.baseId, options.resolve, site(token, signal),
        syntheticTemperature, signal);
      return reply.send(result);
    } catch (error) {
      return reject(reply, error);
    }
  });
  return app;
}
