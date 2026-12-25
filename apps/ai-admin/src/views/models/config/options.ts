export const modes: Record<string, string> = { auto: '自动', fast: '快速', deep: '深度' };
export const purposes = { inference: '推理', summary: '摘要', embedding: '向量化', rerank: '重排', vision: '视觉', ocr: '识别' };
export const priorities = { interactive: '交互', analysis: '分析', index: '索引', backfill: '回填' };
export const actions = {
  save: '保存', test: '测试', publish: '发布', rollback: '回滚', disable: '停用', enable: '恢复',
};
export const fields = { concurrency: '并发', tokens: '累计 Token 配额' };
export const pricing = { ...fields, inputMicros: '输入单价', outputMicros: '输出单价' };
