import 'reflect-metadata';
import { BadRequestException, Body, Controller, HttpCode, Inject, Module, Post } from '@nestjs/common';
import { NestFactory } from '@nestjs/core';
import { FastifyAdapter, type NestFastifyApplication } from '@nestjs/platform-fastify';
import { PROBE, isProbeQuery, type Probe } from '@nexus/probe-contracts';
import { syntheticProbe } from '@nexus/probe-core';

@Controller('probe')
class ProbeController {
  constructor(@Inject(PROBE) private readonly probe: Probe) {}

  @Post()
  @HttpCode(200)
  query(@Body() input: unknown) {
    if (!isProbeQuery(input)) throw new BadRequestException();
    return this.probe.query(input);
  }
}

@Module({ controllers: [ProbeController] })
class ApiModule {}

export function createApp(probe: Probe = syntheticProbe) {
  return NestFactory.create<NestFastifyApplication>(
    { module: ApiModule, providers: [{ provide: PROBE, useValue: probe }] },
    new FastifyAdapter({ bodyLimit: 1024 }),
    { logger: false, abortOnError: false },
  );
}
