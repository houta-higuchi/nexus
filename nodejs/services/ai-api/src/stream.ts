import {
  BadRequestException, Body, ConflictException, Controller, Get, GoneException, Headers, HttpCode,
  Inject, NotFoundException, Param, Post, Res,
} from '@nestjs/common';
import type { FastifyReply } from 'fastify';
import { isProbeCommand, isProbeQuery, validRequestId } from '@nexus/probe-contracts';
import { ProbeRuns } from '@nexus/probe-core';

@Controller('probe/runs')
export class RunController {
  constructor(@Inject(ProbeRuns) private readonly runs: ProbeRuns) {}

  private find(id: string) {
    const run = this.runs.get(id);
    if (!run) throw new NotFoundException();
    return run;
  }

  @Post()
  @HttpCode(202)
  submit(@Body() input: unknown) {
    if (!input || typeof input !== 'object' || !('requestId' in input)) throw new BadRequestException();
    const { requestId, ...query } = input;
    if (!validRequestId(requestId) || !isProbeQuery(query)) throw new BadRequestException();
    const runId = this.runs.submit(requestId, query.code);
    if (!runId) throw new ConflictException();
    return { runId };
  }

  @Post(':id/commands')
  @HttpCode(202)
  command(@Param('id') id: string, @Body() input: unknown) {
    if (!isProbeCommand(input)) throw new BadRequestException();
    const commandId = this.find(id).command(input);
    if (!commandId) throw new ConflictException();
    return { commandId };
  }

  @Get(':id')
  snapshot(@Param('id') id: string) {
    return this.find(id).snapshot();
  }

  @Get(':id/events')
  events(@Param('id') id: string, @Headers('last-event-id') cursor = '0', @Res() reply: FastifyReply) {
    const run = this.find(id);
    const snapshot = run.snapshot();
    const after = Number(cursor);
    if (!/^\d+$/.test(cursor) || after > Number(snapshot.sequence)) throw new BadRequestException();
    if (after < run.oldestCursor) throw new GoneException();
    reply.hijack();
    const stream = reply.raw;
    stream.writeHead(200, { 'content-type': 'text/event-stream', 'cache-control': 'no-store' });
    stream.flushHeaders();
    const detach = run.subscribe(after, frame => {
      stream.write(`id: ${frame.sequence}\nevent: ${frame.type}\ndata: ${JSON.stringify(frame.data)}\n\n`);
      if (frame.type === 'terminal') stream.end();
    });
    stream.once('close', detach);
    if (snapshot.state !== 'Running' && !stream.writableEnded) stream.end();
  }
}
