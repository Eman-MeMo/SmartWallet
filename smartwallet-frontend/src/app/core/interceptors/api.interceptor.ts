import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';
import { SessionStore } from '../auth/session-store.service';
import { CsrfService } from '../auth/csrf.service';
const protectedPosts = new Set(['/api/auth/login', '/api/auth/logout', '/api/auth/change-password', '/api/wallet/deposit', '/api/wallet/withdraw', '/api/wallet/transfer']);
export const apiInterceptor: HttpInterceptorFn = (request, next) => {
  const path = request.url.split('?')[0];
  const needsCsrf = request.method === 'POST' && protectedPosts.has(path);
  const store = inject(SessionStore); const router = inject(Router); const csrf = inject(CsrfService);
  const response = needsCsrf ? csrf.getToken().pipe(switchMap(token => next(request.clone({ setHeaders: { 'X-CSRF-TOKEN': token } })))) : next(request);
  return response.pipe(catchError((error: unknown) => {
    if (path.startsWith('/api/') && path !== '/api/auth/login' && error instanceof HttpErrorResponse && error.status === 401 && store.userId()) { store.clear(); csrf.clear(); router.navigate(['/login'], {queryParams:{reason:'session'}}); }
    return throwError(() => error);
  }));
};
