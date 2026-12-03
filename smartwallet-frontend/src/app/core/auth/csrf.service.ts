import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, defer, finalize, map, of, shareReplay, tap } from 'rxjs';
import { API_BASE } from '../api/api.config';
@Injectable({ providedIn: 'root' })
export class CsrfService {
  private readonly http = inject(HttpClient);
  private token: string | null = null;
  private pending: Observable<string> | null = null;
  private generation = 0;
  getToken(): Observable<string> {
    if (this.token) return of(this.token);
    if (!this.pending) {
      const generation = this.generation;
      const request = defer(() => this.http.get<{ token: string }>(`${API_BASE}/auth/csrf`)).pipe(
        map(response => { if (generation !== this.generation || !response.token?.trim()) throw new Error('CSRF token missing or invalidated'); return response.token; }),
        tap(token => this.token = token), finalize(() => { if (this.pending === request) this.pending = null; }), shareReplay({ bufferSize: 1, refCount: false }));
      this.pending = request;
    }
    return this.pending;
  }
  clear(): void { this.generation++; this.token = null; this.pending = null; }
}
