import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { apiInterceptor } from './api.interceptor';
import { CsrfService } from '../auth/csrf.service';

describe('API CSRF interceptor', () => {
  let http: HttpClient; let mock: HttpTestingController;
  beforeEach(() => { TestBed.configureTestingModule({ providers: [provideHttpClient(withInterceptors([apiInterceptor])), provideHttpClientTesting(), provideRouter([])] }); http = TestBed.inject(HttpClient); mock = TestBed.inject(HttpTestingController); });
  afterEach(() => mock.verify());
  it('waits for the token, then sends it for a protected request', () => {
    http.post('/api/wallet/deposit', {}).subscribe();
    const csrf = mock.expectOne('/api/auth/csrf');
    mock.expectNone('/api/wallet/deposit'); csrf.flush({ token: 'token-value' });
    const req = mock.expectOne('/api/wallet/deposit'); expect(req.request.headers.get('X-CSRF-TOKEN')).toBe('token-value'); req.flush({});
  });
  it('does not send the protected request when token retrieval fails', () => {
    let failed = false;
    http.post('/api/auth/login', {}).subscribe({ error: () => { failed = true; } });
    mock.expectOne('/api/auth/csrf').flush('error', { status: 500, statusText: 'error' }); mock.expectNone('/api/auth/login');
    expect(failed).toBeTrue();
  });
  it('does not attach tokens to unprotected or external URLs', () => {
    http.post('/api/auth/register', {}).subscribe(); const a = mock.expectOne('/api/auth/register'); expect(a.request.headers.has('X-CSRF-TOKEN')).toBeFalse(); a.flush({});
    http.post('https://example.com/api/auth/login', {}).subscribe(); const b = mock.expectOne('https://example.com/api/auth/login'); expect(b.request.headers.has('X-CSRF-TOKEN')).toBeFalse(); b.flush({});
  });
  it('requests a fresh token after clearing identity state', () => {
    const service = TestBed.inject(CsrfService); const tokens: string[] = [];
    service.getToken().subscribe(token => tokens.push(token)); mock.expectOne('/api/auth/csrf').flush({ token: 'one' }); service.clear();
    service.getToken().subscribe(token => tokens.push(token)); mock.expectOne('/api/auth/csrf').flush({ token: 'two' });
    expect(tokens).toEqual(['one', 'two']);
  });
  it('does not send a token to similar paths, other methods, or external hosts', () => {
    const requests = [http.post('/api/auth/login/extra', {}), http.get('/api/wallet/deposit'), http.post('//example.com/api/auth/login', {}), http.post('https://localhost:7260/api/auth/login', {})];
    for (const request of requests) request.subscribe();
    for (const url of ['/api/auth/login/extra', '/api/wallet/deposit', '//example.com/api/auth/login', 'https://localhost:7260/api/auth/login']) {
      const req = mock.expectOne(url); expect(req.request.headers.has('X-CSRF-TOKEN')).toBeFalse(); req.flush({});
    }
  });
  it('rejects a token response that arrives after identity state is cleared', () => {
    const service = TestBed.inject(CsrfService); let rejected = false;
    service.getToken().subscribe({ error: () => rejected = true });
    const old = mock.expectOne('/api/auth/csrf'); service.clear();
    let fresh = ''; service.getToken().subscribe(token => fresh = token);
    const current = mock.expectOne('/api/auth/csrf'); old.flush({ token: 'stale' }); current.flush({ token: 'fresh' });
    expect(rejected).toBeTrue(); expect(fresh).toBe('fresh');
  });
  it('protects every explicitly protected endpoint', () => {
    const paths = ['/api/auth/login', '/api/auth/logout', '/api/auth/change-password', '/api/wallet/deposit', '/api/wallet/withdraw', '/api/wallet/transfer'];
    for (const path of paths) {
      http.post(path, {}).subscribe();
      if (path === paths[0]) mock.expectOne('/api/auth/csrf').flush({ token: 'value' });
      const request = mock.expectOne(path); expect(request.request.headers.get('X-CSRF-TOKEN')).toBe('value'); request.flush({});
    }
    http.get('/api/auth/me').subscribe(); const me = mock.expectOne('/api/auth/me'); expect(me.request.headers.has('X-CSRF-TOKEN')).toBeFalse(); me.flush({});
  });
});
