export type ApiError = {
  code: string;
  message: string;
  details?: unknown;
  traceId: string;
};
