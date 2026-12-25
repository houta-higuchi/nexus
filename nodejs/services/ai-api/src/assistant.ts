import { catalogSkills, type SkillCatalog } from './skills.js';
import {
  Body, Catch, Controller, Delete, ForbiddenException, Get, Headers, HttpCode, Inject, Injectable, Module, Param, Post, Query, Req,
  Res, Scope,
  ServiceUnavailableException, UnauthorizedException, UseFilters, UseGuards,
  type ArgumentsHost, type ExecutionContext, type ExceptionFilter,
} from '@nestjs/common';
import { NestFactory } from '@nestjs/core';
import { FastifyAdapter, type NestFastifyApplication } from '@nestjs/platform-fastify';
import { createTemperatureAnalyses, AnalysisLimitError, type AnalysisOptions, ChatError, memoryChatStore, personalChat, type AssistantReleases, type KnowledgeDirectory, type Principal, type ReadTasks, type syntheticLaunches } from '@nexus/assistant-core';
import type { FastifyRequest, FastifyReply } from 'fastify';
import { createModelLedger, type ModelReleases, type Metering } from '@nexus/model-core';
import { sampleManual, temperatureStatistics, type TemperatureSource } from '@nexus/knowledge-core';
import { temperatureAnalysis } from './temperature-analysis.js';
import { syntheticTemperature, type AnalysisRunner } from '@nexus/tool-core';
import { MemoryError, type PersonalMemory } from '@nexus/memory-core';
import { createFeedbackStore } from '@nexus/evaluation-core';
import { chatExecutor, type ChatSend, type ChatTools } from './chat-model.js';
import type { ChatRetrieval } from './retrieval.js';
import type { Session } from './session.js';

type Statistics = (sub: string, baseId: string) => TemperatureSource | undefined;

type Request = FastifyRequest & { principal: Principal; renew: () => Promise<Principal | null> };

@Injectable()
class SessionGuard {
  constructor(@Inject('AssistantSession') private readonly session: Session) {}

  async canActivate(context: ExecutionContext) {
    const request = context.switchToHttp().getRequest<Request>();
    const token = /^Bearer ([^\s]+)$/i.exec(request.headers.authorization ?? '')?.[1];
    if (!token) throw new UnauthorizedException();
    const user = await this.session(token).catch(error => {
      if (error instanceof ForbiddenException) throw error;
      throw new ServiceUnavailableException();
    });
    if (!user?.sub) throw new UnauthorizedException();
    if (!user.permissions.includes('Assistant.Access')) throw new ForbiddenException();
    request.principal = user;
    request.renew = this.session.bind(null, token);
    return true;
  }
}

@Catch(ChatError, MemoryError)
class ChatErrors implements ExceptionFilter {
  catch(error: ChatError | MemoryError, host: ArgumentsHost) {
    host.switchToHttp().getResponse<FastifyReply>().status(error.status).send({
      statusCode: error.status, code: error instanceof ChatError ? error.code : undefined,
      progress: error instanceof AnalysisLimitError ? error.progress : undefined,
    });
  }
}

@Controller('api/ai')
@UseGuards(SessionGuard)
@UseFilters(ChatErrors)
class AssistantController {
  constructor(
    @Inject('PersonalChat') private readonly chat: ReturnType<typeof personalChat>,
    @Inject('PersonalMemory') private readonly memory: PersonalMemory | null,
    @Inject('Feedback') private readonly feedback: ReturnType<typeof createFeedbackStore>,
    @Inject('Analysis') private readonly analysis: ReturnType<typeof temperatureAnalysis>,
    @Inject('Statistics') private readonly statistics: Statistics | null,
    @Inject('Ledger') private readonly ledger: Metering['ledger'],
  ) {}

  @Post('knowledge-bases/:base/temperature-analyses')
  calculate(@Req() request: Request, @Param('base') base: string, @Body() body: unknown) {
    return this.analysis(request, base, { body });
  }

  @Get('knowledge-bases/:base/temperature-analyses/:id')
  review(@Req() request: Request, @Param('base') base: string, @Param('id') id: string) {
    return this.analysis(request, base, { id });
  }

  @Get('knowledge-bases/:base/temperature-analyses/:id/chart')
  chart(@Req() request: Request, @Param('base') base: string, @Param('id') id: string) {
    return this.analysis(request, base, { id, chart: true });
  }

  @Post('knowledge-bases/:id/temperature-statistics')
  @HttpCode(200)
  async temperatures(@Req() request: Request, @Param('id') id: string) {
    const { sub } = request.principal;
    const source = this.statistics?.(sub, id);
    if (!source) throw new ForbiddenException();
    const report = await temperatureStatistics(source, syntheticTemperature, AbortSignal.timeout(10_000), async () => {
      const user = await request.renew();
      return user?.sub === sub && user.permissions.includes('Assistant.Access');
    }).catch(() => { throw new ServiceUnavailableException(); });
    if (!report) throw new ForbiddenException();
    return report;
  }

  @Get('tasks')
  tasks(@Req() request: Request) {
    return this.chat.list(request.principal);
  }

  @Post('tasks/:id/ack')
  @HttpCode(204)
  async ack(@Req() request: Request, @Param('id') id: string) {
    await this.chat.sync(request.principal, id);
    await this.chat.ack(request.principal, id);
  }

  @Get('assistants')
  assistants(@Req() request: Request) {
    const catalog = this.chat.assistants(request.principal);
    return this.memory ? catalog.map(item => ({ ...item, personalMemory: true })) : catalog;
  }

  @Get('conversations')
  library(@Req() request: Request, @Query() query: unknown) {
    return this.chat.library(request.principal, query);
  }

  @Delete('conversations/:id')
  @HttpCode(204)
  async remove(@Req() request: Request, @Param('id') id: string) {
    await this.chat.sync(request.principal, id);
    return this.chat.remove(request.principal, id);
  }

  @Post('conversations/:id/changes')
  @HttpCode(204)
  async change(@Req() request: Request, @Param('id') id: string, @Body() body: unknown) {
    await this.chat.sync(request.principal, id);
    return this.chat.change(request.principal, id, body);
  }

  @Post('conversations')
  async create(@Req() request: Request, @Body() body: unknown) {
    await this.chat.load(request.principal);
    return this.chat.create(request.principal, body);
  }

  @Get('conversations/:id/memory')
  async settings(@Req() request: Request, @Param('id') id: string) {
    if (!this.memory) throw new ChatError(404);
    await this.chat.sync(request.principal, id);
    return this.memory.settings(this.chat.memoryScope(request.principal, id));
  }

  @Post('conversations/:id/memory')
  @HttpCode(200)
  async updateSettings(@Req() request: Request, @Param('id') id: string, @Body() body: unknown) {
    if (!this.memory) throw new ChatError(404);
    await this.chat.sync(request.principal, id);
    return this.memory.change(this.chat.memoryScope(request.principal, id), body);
  }

  @Post('conversations/:id/messages')
  @HttpCode(202)
  async submit(@Req() request: Request, @Param('id') id: string, @Body() body: unknown) {
    await this.chat.sync(request.principal, id);
    return this.chat.submit(request.principal, id, body);
  }

  @Post('runs/:id/commands')
  @HttpCode(202)
  async command(@Req() request: Request, @Param('id') id: string, @Body() body: unknown) {
    await this.chat.sync(request.principal, id);
    return this.chat.command(request.principal, id, body, request.renew);
  }

  @Get('runs/:id')
  async snapshot(@Req() request: Request, @Param('id') id: string) {
    await this.chat.sync(request.principal, id);
    return this.chat.snapshot(request.principal, id);
  }

  @Post('runs/:id/feedback')
  async report(@Req() request: Request, @Param('id') id: string, @Body() body: unknown) {
    await this.chat.sync(request.principal, id);
    const target = this.chat.feedbackTarget(request.principal, id);
    const models = this.ledger.records(id).map(call => ({
      id: call.id, turn: call.turn, attempt: call.attempt, purpose: call.purpose,
      model: call.model, deployment: call.deployment, revision: call.revision, outcome: call.outcome,
      durationMs: call.durationMs, priceRevision: call.price?.revision,
      costSource: call.costSource, costMicros: call.costMicros, usage: call.usage,
    }));
    // 仅从本次已发布的合成手册定位提取结构化事实，不转存问题、摘录或用户修正。
    const cited = target.evidence.find(e => 'fileId' in e &&
      e.fileId === sampleManual.fileId && e.versionId === sampleManual.versionId);
    let manual;
    if (cited && 'fileId' in cited) {
      const { locator, excerpt } = await this.chat.evidence(request.principal, id, cited.evidenceId);
      const match = /^(E\d{3}) 上限为 (\d{1,4})℃。$/.exec(excerpt);
      if (locator.kind === 'lines' && match && sampleManual.lines[locator.line - 1] === excerpt) {
        manual = { ...cited, line: locator.line, code: match[1]!, celsius: Number(match[2]) };
      }
    }
    const result = this.feedback.submit({ ...target, models }, body, manual);
    if (result === 'invalid') throw new ChatError(400);
    if (result === 'conflict') throw new ChatError(409);
    if (result === 'full') throw new ChatError(503);
    return result;
  }

  @Get('runs/:id/evidence/:evidenceId')
  async evidence(@Req() request: Request, @Param('id') id: string, @Param('evidenceId') evidenceId: string) {
    await this.chat.sync(request.principal, id);
    return this.chat.evidence(request.principal, id, evidenceId);
  }

  @Get('runs/:id/events')
  async events(@Req() request: Request, @Param('id') id: string,
    @Headers('last-event-id') cursor = '0', @Res() reply: FastifyReply) {
    await this.chat.sync(request.principal, id);
    const events = this.chat.observe(request.principal, id, cursor);
    reply.hijack();
    const stream = reply.raw;
    stream.writeHead(200, { 'content-type': 'text/event-stream', 'cache-control': 'no-store' });
    stream.flushHeaders();
    const detach = events.subscribe(frame => {
      stream.write(`id: ${frame.sequence}\nevent: ${frame.type}\ndata: ${JSON.stringify(frame.data)}\n\n`);
      if (frame.type === 'terminal') stream.end();
    });
    stream.once('close', detach);
    if (events.finished() && !stream.writableEnded) stream.end();
  }

  @Get('conversations/:id')
  async read(@Req() request: Request, @Param('id') id: string) {
    await this.chat.sync(request.principal, id);
    return this.chat.read(request.principal, id);
  }
}

@Module({})
class AssistantModule {}

export function createAssistantApp(options: {
  session: Session;
  models?: ModelReleases;
  assistants?: AssistantReleases;
  memory?: PersonalMemory;
  feedback?: ReturnType<typeof createFeedbackStore>;
  knowledge?: KnowledgeDirectory;
  statistics?: Statistics;
  analysisRunner?: AnalysisRunner;
  analysisOptions?: AnalysisOptions;
  retrieval?: ChatRetrieval;
  allowsSyntheticDevice?: (userId: string, assistantId: string, deviceId: string) => boolean;
  launches?: ReturnType<typeof syntheticLaunches>;
  send?: ChatSend;
  tools?: ChatTools;
  skillCatalog?: SkillCatalog;
  readTasks?: ReadTasks;
  ledger?: Metering['ledger'];
  https?: { key: Buffer; cert: Buffer };
}) {
  const store = memoryChatStore();
  const skills = options.skillCatalog && catalogSkills(options.skillCatalog, options.tools);
  const ledger = options.models?.ledger ?? options.ledger ?? createModelLedger({ perRun: { requestsPerMinute: 32 } });
  const adapter = new FastifyAdapter({ bodyLimit: 65_536, ...options.https && { https: options.https } });
  const analyses = createTemperatureAnalyses(options.analysisOptions);
  adapter.getInstance().addHook('onClose', async () => analyses.close());
  adapter.getInstance().addHook('onRequest', async (_request, reply) => {
    reply.header('Cache-Control', 'no-store');
  });
  return NestFactory.create<NestFastifyApplication>({
    module: AssistantModule,
    controllers: [AssistantController],
    providers: [
      { provide: 'PersonalMemory', useValue: options.memory ?? null },
      { provide: 'Feedback', useValue: options.feedback ?? createFeedbackStore() },
      { provide: 'Analysis', useValue: temperatureAnalysis(analyses, options.statistics, options.analysisRunner) },
      { provide: 'Statistics', useValue: options.statistics ?? null },
      { provide: 'Ledger', useValue: ledger },
      { provide: 'AssistantSession', useValue: options.session },
      {
        provide: 'PersonalChat', scope: Scope.REQUEST,
        useFactory: () => personalChat(
          chatExecutor(ledger, options.send, skills?.tools ?? options.tools, options.retrieval, options.memory, options.models),
          store, options.launches, options.knowledge, options.readTasks, options.assistants, options.allowsSyntheticDevice, skills?.directory, options.models?.allows,
        ),
      },
    ],
  }, adapter, { logger: false, abortOnError: false });
}
