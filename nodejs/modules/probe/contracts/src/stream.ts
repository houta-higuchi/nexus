export interface ProbeEvent {
  sequence: string;
  type: 'state' | 'progress' | 'terminal';
  data: {
    state: 'Running' | 'Completed' | 'Failed' | 'Cancelled';
    statusText: string;
  };
}

export type ProbeSnapshot = ProbeEvent['data'] & { runId: string; sequence: string };

// 客户端按单一 Run 合并可见事件，重连时可从新快照重新开始。
export function applyProbeEvent(view: ProbeSnapshot, frame: ProbeEvent): ProbeSnapshot {
  if (BigInt(frame.sequence) <= BigInt(view.sequence)) return view;
  return { ...view, ...frame.data, sequence: frame.sequence };
}

export function validRequestId(id: unknown): id is string {
  return typeof id === 'string' && /^[A-Za-z0-9_-]{1,64}$/.test(id);
}

export type ProbeCommand =
  | { requestId: string; action: 'steer' | 'followUp'; text: string }
  | { requestId: string; action: 'cancel'; text?: never };

export function isProbeCommand(value: unknown): value is ProbeCommand {
  if (!value || typeof value !== 'object' || !('requestId' in value) || !validRequestId(value.requestId) ||
      !('action' in value)) return false;
  if (value.action === 'cancel') return Object.keys(value).length === 2;
  return Object.keys(value).length === 3 && (value.action === 'steer' || value.action === 'followUp') &&
    'text' in value && typeof value.text === 'string' && value.text.trim().length > 0 && value.text.length <= 256;
}
