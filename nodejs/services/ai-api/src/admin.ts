import { createSkillReleases, SkillError, type SkillReleases } from '@nexus/skill-core';
import {
  BadRequestException, Body, ConflictException, HttpCode, Post, Controller, ForbiddenException, Get, Inject, Injectable, Module, NotFoundException, Param, Req,
  ServiceUnavailableException, UnauthorizedException, UseGuards, type ExecutionContext,
} from '@nestjs/common';
import { NestFactory } from '@nestjs/core';
import { FastifyAdapter, type NestFastifyApplication } from '@nestjs/platform-fastify';
import { ChatError, createAssistantReleases, type AssistantReleases } from '@nexus/assistant-core';
import { createModelLedger, ModelConfigError, type ModelReleases } from '@nexus/model-core';
import { experiment, replayManual, replayComparison } from './regression.js';
import { chatExecutor } from './chat-model.js';
import { createFeedbackStore } from '@nexus/evaluation-core';
import { createToolCatalog, isReleaseCommand, createHttpTools, HttpToolError, type TrustedHttpService } from '@nexus/tool-core';
import type { createKnowledgeDirectory } from '@nexus/knowledge-core';
import type { FastifyRequest } from 'fastify';

type Knowledge = ReturnType<typeof createKnowledgeDirectory>;
type Principal = { sub: string; permissions: readonly string[] };
type AdminSession = (token: string) => Promise<Principal | null>;
type Catalog = ReturnType<typeof createToolCatalog>;
type Request = FastifyRequest & { principal: Principal };

@Injectable()
class AdminGuard {
  constructor(@Inject('AdminSession') private readonly session: AdminSession) {}

  async canActivate(context: ExecutionContext) {
    const request = context.switchToHttp().getRequest<Request>();
    const token = /^Bearer ([^\s]+)$/i.exec(request.headers.authorization ?? '')?.[1];
    if (!token) throw new UnauthorizedException();
    const user = await this.session(token).catch(error => {
      if (error instanceof ForbiddenException) throw error;
      throw new ServiceUnavailableException();
    });
    if (!user?.sub) throw new UnauthorizedException();
    if (!Array.isArray(user.permissions) || !user.permissions.includes('AiAdmin.Access')) {
      throw new ForbiddenException();
    }
    request.principal = user;
    return true;
  }
}

@Controller('api/ai-admin')
@UseGuards(AdminGuard)
class AdminController {
  constructor(
    @Inject('ModelReleases') private readonly models: ModelReleases | null,
    @Inject('SkillReleases') private readonly skills: SkillReleases,
    @Inject('AssistantReleases') private readonly assistants: AssistantReleases,
    @Inject('HttpTools') private readonly httpTools: ReturnType<typeof createHttpTools>,
    @Inject('ToolCatalog') private readonly catalog: Catalog,
    @Inject('Knowledge') private readonly knowledge: Knowledge | null,
    @Inject('Feedback') private readonly feedback: ReturnType<typeof createFeedbackStore>,
  ) {}

  private async modelAction(user: Principal, command?: { body: unknown }) {
    if (!this.models) throw new NotFoundException();
    try {
      return command ? await this.models.change(user, command.body) : this.models.directory(user);
    } catch (error) {
      if (!(error instanceof ModelConfigError)) throw error;
      if (error.status === 400) throw new BadRequestException();
      if (error.status === 403) throw new ForbiddenException();
      throw new ConflictException();
    }
  }

  @Get('models')
  modelsDirectory(@Req() request: Request) {
    return this.modelAction(request.principal);
  }

  @Post('models')
  @HttpCode(200)
  changeModels(@Req() request: Request, @Body() body: unknown) {
    return this.modelAction(request.principal, { body });
  }

  private skillAction(user: Principal, command?: { body: unknown }) {
    try {
      const tools = this.catalog.directory(user);
      if (!tools) throw new ForbiddenException();
      const targets = this.assistants.directory(user).filter(row => row.active).map(({ assistantId }) => ({
        assistantId,
        tools: tools.filter(t => t.availability === 'available' && t.assistants.includes(assistantId))
          .map(({ name, version }) => ({ name, version })),
      }));
      if (command) return this.skills.change(user, command.body, targets);
      return { ...this.skills.directory(user), targets };
    } catch (error) {
      if (!(error instanceof SkillError || error instanceof ChatError)) throw error;
      if (error.status === 400) throw new BadRequestException();
      if (error.status === 403) throw new ForbiddenException();
      throw new ConflictException();
    }
  }

  @Get('skills')
  skillDirectory(@Req() request: Request) {
    return this.skillAction(request.principal);
  }

  @Post('skills')
  @HttpCode(200)
  changeSkill(@Req() request: Request, @Body() body: unknown) {
    return this.skillAction(request.principal, { body });
  }

  @Get('assistants')
  directory(@Req() request: Request) {
    try { return this.assistants.directory(request.principal); }
    catch (error) {
      if (error instanceof ChatError) throw new ForbiddenException();
      throw error;
    }
  }

  @Post('assistants')
  @HttpCode(200)
  async changeAssistant(@Req() request: Request, @Body() body: unknown) {
    try {
      return await this.assistants.change(request.principal, body, chatExecutor(createModelLedger()));
    } catch (error) {
      if (!(error instanceof ChatError)) throw error;
      if (error.status === 400) throw new BadRequestException();
      if (error.status === 403) throw new ForbiddenException();
      throw new ConflictException();
    }
  }

  @Post('feedback/:id/samples')
  review(@Req() request: Request, @Param('id') id: string, @Body() body: unknown) {
    const result = this.feedback.review(request.principal, id, body);
    if (result === 'forbidden') throw new ForbiddenException();
    if (result === 'invalid') throw new BadRequestException();
    if (result === 'full') throw new ServiceUnavailableException();
    if (!result) throw new NotFoundException();
    return result;
  }

  @Post('feedback/comparisons')
  @HttpCode(200)
  async compare(@Req() request: Request, @Body() body: unknown) {
    const result = await this.feedback.compare(request.principal, body, replayComparison);
    if (result === 'forbidden') throw new ForbiddenException();
    if (result === 'invalid') throw new BadRequestException();
    if (!result) throw new NotFoundException();
    return { ...result, experiment };
  }

  @Post('feedback/:id/checks')
  @HttpCode(200)
  async check(@Req() request: Request, @Param('id') id: string, @Body() body: unknown) {
    const result = await this.feedback.check(request.principal, id, body, replayManual);
    if (result === 'forbidden') throw new ForbiddenException();
    if (result === 'invalid') throw new BadRequestException();
    if (!result) throw new NotFoundException();
    return result;
  }

  @Get('feedback/:id')
  diagnose(@Req() request: Request, @Param('id') id: string) {
    const result = this.feedback.diagnose(request.principal, id);
    if (result === 'forbidden') throw new ForbiddenException();
    if (!result) throw new NotFoundException();
    return result;
  }

  @Get('knowledge-bases/:id/members')
  members(@Req() request: Request, @Param('id') id: string) {
    const members = this.knowledge?.members(request.principal, id);
    if (!members) throw new ForbiddenException();
    return members;
  }

  private async httpAction<T>(action: () => T) {
    try { return await action(); }
    catch (error) {
      if (!(error instanceof HttpToolError)) throw error;
      if (error.status === 400) throw new BadRequestException();
      if (error.status === 403) throw new ForbiddenException();
      if (error.status === 409) throw new ConflictException();
      throw new ServiceUnavailableException();
    }
  }

  @Get('tools/http')
  services(@Req() request: Request) {
    return this.httpAction(() => this.httpTools.list(request.principal));
  }

  @Get('tools/http/:service')
  operations(@Req() request: Request, @Param('service') id: string) {
    return this.httpAction(() => this.httpTools.preview(request.principal, id));
  }

  @Post('tools/http/:service')
  @HttpCode(200)
  importOperation(@Req() request: Request, @Param('service') id: string, @Body() body: unknown) {
    return this.httpAction(() => this.httpTools.register(request.principal, id, body));
  }

  @Get('tools/releases')
  releases(@Req() request: Request) {
    const result = this.catalog.releases(request.principal);
    if (!result) throw new ForbiddenException();
    return result;
  }

  @Post('tools/releases')
  @HttpCode(200)
  async release(@Req() request: Request, @Body() body: unknown) {
    if (!isReleaseCommand(body)) throw new BadRequestException();
    const result = await this.catalog.release(request.principal, body);
    if (result === 'forbidden') throw new ForbiddenException();
    if (result === 'conflict') throw new ConflictException();
    return { revision: body.revision + 1 };
  }

  @Get('tools')
  tools(@Req() request: Request) {
    const result = this.catalog.directory(request.principal);
    if (!result) throw new ForbiddenException();
    return result;
  }
}

@Module({})
class AdminModule {}

export function createAdminApp({ models, httpServices = [], session, knowledge, skills = createSkillReleases(), assistants = createAssistantReleases(), feedback = createFeedbackStore(), catalog = createToolCatalog() }: {
  models?: ModelReleases;
  httpServices?: TrustedHttpService[];
  skills?: SkillReleases;
  assistants?: AssistantReleases;
  feedback?: ReturnType<typeof createFeedbackStore>;
  session: AdminSession; catalog?: Catalog; knowledge?: Knowledge;
}) {
  const adapter = new FastifyAdapter({ bodyLimit: 1024 });
  adapter.getInstance().addHook('onRoute', route => {
    if (route.url === '/api/ai-admin/models' && route.method === 'POST') route.bodyLimit = 16 * 1024;
    if (route.url === '/api/ai-admin/skills' && route.method === 'POST') route.bodyLimit = 128 * 1024;
  });
  adapter.getInstance().addHook('onRequest', async (_request, reply) => {
    reply.header('Cache-Control', 'no-store');
  });
  return NestFactory.create<NestFastifyApplication>({
    module: AdminModule,
    controllers: [AdminController],
    providers: [
      { provide: 'ModelReleases', useValue: models ?? null },
      { provide: 'SkillReleases', useValue: skills },
      { provide: 'Feedback', useValue: feedback },
      { provide: 'AssistantReleases', useValue: assistants },
      { provide: 'AdminSession', useValue: session },
      { provide: 'HttpTools', useValue: createHttpTools(httpServices, catalog) },
      { provide: 'ToolCatalog', useValue: catalog },
      { provide: 'Knowledge', useValue: knowledge ?? null },
    ],
  }, adapter, { logger: false, abortOnError: false });
}
