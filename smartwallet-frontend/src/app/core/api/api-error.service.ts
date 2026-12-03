import { HttpErrorResponse } from '@angular/common/http';
import { Injectable } from '@angular/core';
export interface ApiError { status: number; message: string; validationErrors: string[]; retryAfter: string | null; traceId: string | null; }
@Injectable({ providedIn: 'root' })
export class ApiErrorService {
  normalize(error: HttpErrorResponse): ApiError {
    const body = error.error && typeof error.error === 'object' ? error.error : {};
    const raw: unknown = body.errors;
    const validationErrors = (Array.isArray(raw) ? raw : raw && typeof raw === 'object' ? Object.values(raw).flat() : []).filter((v): v is string => typeof v === 'string');
    const fallback = error.status === 0 ? 'Unable to connect. Please check your connection.' : error.status === 401 ? 'Your session is not authorized.' : error.status === 429 ? 'Too many requests. Please try again later.' : 'Something went wrong. Please try again.';
    const message = error.status >= 500 ? fallback : (typeof body.detail === 'string' && body.detail) || (typeof body.message === 'string' && body.message) || validationErrors[0] || (typeof body.title === 'string' && body.title) || fallback;
    return { status: error.status, message, validationErrors, retryAfter: error.headers.get('Retry-After'), traceId: typeof body.traceId === 'string' ? body.traceId : null };
  }
}
