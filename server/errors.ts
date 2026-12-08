// Errors raised by the museum services. Their message is in French: it is shown to the AI (MCP, guide) or the site.

export type ServiceErrorCode =
  | 'invalid_input'
  | 'not_found'
  | 'visit_not_found'
  | 'visitor_offline'
  | 'too_many_visits'
  | 'too_many_streams'
  | 'guide_unavailable'
  | 'guide_busy'
  | 'unauthorized'
  | 'unsupported';

const HTTP_STATUS: Record<ServiceErrorCode, number> = {
  invalid_input: 400,
  not_found: 404,
  visit_not_found: 404,
  visitor_offline: 409,
  too_many_visits: 429,
  too_many_streams: 429,
  guide_unavailable: 503,
  guide_busy: 409,
  unauthorized: 401,
  unsupported: 422,
};

export class ServiceError extends Error {
  readonly code: ServiceErrorCode;
  constructor(code: ServiceErrorCode, message: string) {
    super(message);
    this.name = 'ServiceError';
    this.code = code;
  }
  get status(): number {
    return HTTP_STATUS[this.code];
  }
}
