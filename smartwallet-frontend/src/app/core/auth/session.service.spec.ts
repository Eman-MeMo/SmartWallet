import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter, Router } from '@angular/router';
import { SessionService } from './session.service';
import { apiInterceptor } from '../interceptors/api.interceptor';

describe('Session', () => {
 let session:SessionService;let http:HttpTestingController;
 beforeEach(()=>{TestBed.configureTestingModule({providers:[provideRouter([]),provideHttpClient(withInterceptors([apiInterceptor])),provideHttpClientTesting()]});session=TestBed.inject(SessionService);http=TestBed.inject(HttpTestingController);});
 afterEach(()=>http.verify());
 it('logs in with anonymous CSRF, renews it for the authenticated identity and reads the session',()=>{
  let done=false;session.login(' user@example.com ','secret').subscribe(()=>done=true);
  http.expectOne('/api/auth/csrf').flush({token:'anonymous'});const login=http.expectOne('/api/auth/login');expect(login.request.headers.get('X-CSRF-TOKEN')).toBe('anonymous');expect(login.request.body.email).toBe('user@example.com');login.flush(null,{status:204,statusText:'No Content'});
  http.expectOne('/api/auth/csrf').flush({token:'authenticated'});const me=http.expectOne('/api/auth/me');expect(me.request.headers.has('X-CSRF-TOKEN')).toBeFalse();me.flush({userId:'test-id'});expect(session.store.userId()).toBe('test-id');expect(done).toBeTrue();
  session.logout().subscribe();const logout=http.expectOne('/api/auth/logout');expect(logout.request.headers.get('X-CSRF-TOKEN')).toBe('authenticated');logout.flush(null,{status:204,statusText:'No Content'});expect(session.store.userId()).toBeNull();
 });
 it('does not treat a network failure as an expired session',()=>{let failed=false;session.check().subscribe({error:()=>failed=true});http.expectOne('/api/auth/me').error(new ProgressEvent('error'));expect(failed).toBeTrue();});
 it('clears session on a protected 401',()=>{session.store.setUser('test-id');const router=TestBed.inject(Router);const navigate=spyOn(router,'navigate').and.resolveTo(true);TestBed.inject(HttpClient).get('/api/wallet/me').subscribe({error:()=>{}});http.expectOne('/api/wallet/me').flush(null,{status:401,statusText:'Unauthorized'});expect(session.store.userId()).toBeNull();expect(navigate).toHaveBeenCalled();});
 it('restores a session from the server after refresh',()=>{let value=false;session.check().subscribe(v=>value=v);http.expectOne('/api/auth/me').flush({userId:'restored'});expect(value).toBeTrue();expect(session.store.userId()).toBe('restored');});
});
