import type { AgentPorts } from '@nexus/agent-runtime';
import type { DataLevel, ModelPart } from '@nexus/model-contracts';
import { createModelSession, type ModelOptions } from '@nexus/model-core';

type Reply = Awaited<ReturnType<AgentPorts['model']>>;

interface AgentModelOptions extends Omit<ModelOptions<Reply>, 'purpose'> {
  classify(part: Omit<ModelPart, 'level'>): DataLevel | undefined;
}

// 在每次 Run 的 setup 内装配。系统、工具声明和历史共同进入同一次出站检查。
export function createAgentModel(options: AgentModelOptions): AgentPorts['model'] {
  const session = createModelSession({ ...options, purpose: 'inference' });
  function part(kind: ModelPart['kind'], content: string): ModelPart {
    return { kind, content, level: options.classify({ kind, content }) };
  }
  return ({ instructions, tools, messages }, signal) => {
    const parts = [part('system', instructions)];
    if (tools.length) parts.push(part('tools', JSON.stringify(tools)));
    for (const message of messages) parts.push(part(message.role, JSON.stringify(message)));
    return session.invoke({ parts, toolProtocol: 'nexus-v1' }, signal);
  };
}
