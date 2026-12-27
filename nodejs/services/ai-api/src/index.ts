import 'reflect-metadata';
import { BadRequestException, Body, Controller, HttpCode, Inject, Module, Post, NotFoundException } from '@nestjs/common';
import { NestFactory } from '@nestjs/core';
import { FastifyAdapter, type NestFastifyApplication } from '@nestjs/platform-fastify';
import { PROBE, isProbeQuery, type Probe } from '@nexus/probe-contracts';
import { runAgent, type AgentPorts, type RuntimeTool } from '@nexus/agent-runtime';
import { RunController } from './stream.js';
import { ProbeRuns, syntheticProbe } from '@nexus/probe-core';

type SetupAgent = (device: RuntimeTool) => AgentPorts;


function deviceTool(probe: Probe): RuntimeTool {
  return {
    name: 'device_limit',
    description: '查询合成设备温度上限（摄氏度）',
    parameters: {
      type: 'object', properties: { code: { type: 'string', pattern: '^E[0-9]{3}$' } },
      required: ['code'], additionalProperties: false,
    },
    async execute(input, _id, signal) {
      if (!isProbeQuery(input)) throw new Error('设备编号无效');
      return JSON.stringify(await probe.query(input, signal));
    },
  };
}

@Controller('probe')
class ProbeController {
  constructor(
    @Inject(PROBE) private readonly probe: Probe,
    @Inject(ProbeRuns) private readonly runs: ProbeRuns | null,
  ) {}

  @Post('agent')
  @HttpCode(200)
  async agent(@Body() input: unknown) {
    if (!this.runs) throw new NotFoundException();
    if (!isProbeQuery(input)) throw new BadRequestException();
    return { answer: await this.runs.immediate(input.code) };
  }

  @Post()
  @HttpCode(200)
  query(@Body() input: unknown) {
    if (!isProbeQuery(input)) throw new BadRequestException();
    return this.probe.query(input);
  }
}

@Module({ controllers: [ProbeController] })
class ApiModule {}

export function createApp(probe: Probe = syntheticProbe, setup: SetupAgent | null = null) {
  const runs = setup && new ProbeRuns((prompt, progress, controls) => {
    const ports = setup(deviceTool(probe));
    return runAgent(prompt, {
      ...ports,
      onEvent(event) {
        ports.onEvent?.(event);
        if (event.type !== 'text') progress(event.type === 'tool-start');
      },
    }, controls);
  });
  return NestFactory.create<NestFastifyApplication>(
    {
      module: ApiModule,
      controllers: runs ? [RunController] : [],
      providers: [
        { provide: PROBE, useValue: probe },
        { provide: ProbeRuns, useValue: runs },
      ],
    },
    new FastifyAdapter({ bodyLimit: 1024 }),
    { logger: false, abortOnError: false },
  );
}

export { createAgentModel } from './model.js';
export { createAssistantApp } from './assistant.js';
export { assistantSession, iamSession, personalSession } from './session.js';
export { adminSession, createAdminApp } from './admin.js';
export { catalogToolChat } from './catalog-tools.js';
export { syntheticChatTools } from './query-tools.js';
export type { ChatTools } from './chat-model.js';
export { createFileReads } from './file-reads.js';
export type { ChatRetrieval } from './retrieval.js';
export { createManagedModels } from './managed-models.js';
export { registerFileJobVerification } from './file-job-verify.js';
export { fileJobSite, fileJobWorker, fileDisclosureWorker } from './file-job-execution.js';
export { fileAnswerWorker } from './file-answer-worker.js';
export { fileAnswerResource } from './file-answer.js';
export { createStatisticsApp } from './statistics.js';
export { openAttachments } from '@nexus/assistant-core';
export { attachmentAnswerWorker, purgeAttachments } from './attachment-worker.js';
export { createAttachmentApp, registerAttachmentVerification } from './private-attachments.js';
