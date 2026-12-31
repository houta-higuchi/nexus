export class ChatError extends Error {
  constructor(readonly status: 400 | 403 | 404 | 409 | 410 | 503, readonly code?: 'reanalyze') {
    super('无法处理会话请求');
  }
}
