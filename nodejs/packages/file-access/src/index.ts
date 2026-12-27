import type { TaskRecord } from './iam.js';
import { id, proof, type Version } from './validation.js';

export { decodeFileJson, json as readFileJson, iamDenial, machineToken, delegatedRead, taskSubmitter, taskExecutor, type TaskRecord } from './iam.js';

export type { Version } from './validation.js';
export type Delegation = Readonly<{ actor: string; proof: string }>;

type Identity =
  | (Delegation & { mode: 'delegated' })
  | { mode: 'machine'; proof: string }
  | { mode: 'onBehalfTask'; actor: string; taskId: string };
const operations = ['query', 'resume', 'tool', 'rerank', 'model', 'replay', 'preview', 'download'] as const;
export type Operation = typeof operations[number];
type Request = Readonly<{ identity: Identity; operation: Operation | 'index'; target: Version; signal: AbortSignal }>;

// 宿主注入的适配器必须按请求核实证明、主体、服务、资料范围和具体版本。
// 这是 AI 内部的结果投影，不是 IAM 的网络响应。任务准入不代替文件授权。
export interface FilePorts<T> {
  admit?(task: TaskRecord, signal: AbortSignal): Promise<{ actor: string; taskId: string } | null>;
  authorize(request: Request): Promise<{
    service: boolean;
    subject: boolean;
    scope: boolean;
    version: boolean;
    snapshot: string;
  } | null>;
  execute(request: Request & { snapshot: string }): Promise<T>;
}

const denied = Object.freeze({ status: 'denied' } as const);
const unavailable = Object.freeze({ status: 'unavailable' } as const);

export function fileAccess<T>(ports: FilePorts<T>) {
  async function run(identity: Identity, operation: Request['operation'], target: Version, signal: AbortSignal,
    taskProof?: string) {
    if (!target || Object.keys(target).length !== 2 ||
        !Object.hasOwn(target, 'fileId') || !Object.hasOwn(target, 'versionId') ||
        !proof(identity.mode === 'onBehalfTask' ? taskProof : identity.proof) ||
        (identity.mode === 'machine'
          ? operation !== 'index'
          : !proof(identity.actor) || operation === 'index' || !operations.includes(operation))) return denied;

    const version = Object.freeze({ fileId: target.fileId, versionId: target.versionId });
    if (!id(version.fileId) || !id(version.versionId)) return denied;
    const request = Object.freeze({ identity: Object.freeze(identity), operation, target: version, signal });
    try {
      signal.throwIfAborted();
      if (identity.mode === 'onBehalfTask') {
        const { actor, taskId } = identity;
        if (!id(taskId) || !taskProof) return denied;
        if (!ports.admit) return unavailable;
        const admitted = await ports.admit({ actor, taskId, proof: taskProof }, signal);
        if (!admitted || admitted.actor !== actor || admitted.taskId !== taskId) return denied;
        signal.throwIfAborted();
      }
      const decision = await ports.authorize(request);
      if (decision === null) return denied;
      const { service, subject, scope, version, snapshot } = decision;
      const grants = [service, subject, scope, version];
      if (grants.includes(false)) return denied;
      if (!grants.every(grant => grant === true) || !proof(snapshot)) return unavailable;
      signal.throwIfAborted();
      const value = await ports.execute({ ...request, snapshot });
      signal.throwIfAborted();
      return { status: 'ok', value } as const;
    } catch {
      return unavailable;
    }
  }
  return {
    index: (proof: string, target: Version, signal = AbortSignal.timeout(30_000)) =>
      run({ mode: 'machine', proof }, 'index', target, signal),
    delegated: (user: Delegation, op: Operation, target: Version, signal = AbortSignal.timeout(30_000)) =>
      run({ mode: 'delegated', actor: user.actor, proof: user.proof }, op, target, signal),
    task: (task: TaskRecord, op: Operation, target: Version, signal = AbortSignal.timeout(30_000)) =>
      run({ mode: 'onBehalfTask', actor: task.actor, taskId: task.taskId }, op, target, signal, task.proof),
  };
}
export { onlineFileReader, workerFileReader } from './online.js';
export { retirementAuthority } from './retirement.js';
export { ScopeError, type ScopeTrace, type ScopeService, type ScopeConfig } from './scope.js';
export { attachmentSite, attachmentWorker, attachmentVerifier } from './attachments.js';
export { statisticsSite } from './statistics.js';
