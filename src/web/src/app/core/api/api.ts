import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';

/**
 * Every API call carries the CSRF header the server requires on writes (see api Program.cs).
 * @param req The outgoing request.
 * @param next Passes the request on.
 */
export const apiInterceptor: HttpInterceptorFn = (req, next) =>
  next(req.url.startsWith('/api') ? req.clone({ setHeaders: { 'X-Requested-With': 'XMLHttpRequest' } }) : req);

export interface Problem {
  status: number;
  type?: string;
  title: string;
  errors?: Record<string, string[]>;
}

/**
 * Turns an HTTP error into the server's ProblemDetails (or a generic message).
 * @param err The caught error.
 */
export function problem(err: unknown): Problem {
  if (err instanceof HttpErrorResponse) {
    const body = (err.error ?? {}) as Partial<Problem>;
    const fieldErrors = body.errors ? Object.values(body.errors).flat() : [];
    return {
      status: err.status,
      type: body.type,
      errors: body.errors,
      title:
        fieldErrors[0] ??
        body.title ??
        (err.status === 0 ? 'Can’t reach the server. Check your connection.' : 'Something went wrong. Try again.'),
    };
  }
  return { status: 0, title: 'Something went wrong. Try again.' };
}
