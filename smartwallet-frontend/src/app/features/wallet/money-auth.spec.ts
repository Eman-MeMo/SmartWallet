import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { apiInterceptor } from '../../core/interceptors/api.interceptor';
import { MoneyOperationService } from './money-operation.service';
describe('Financial request authentication',()=>{
 it('sends the verified identity, CSRF token and idempotency key together',()=>{
  sessionStorage.clear();TestBed.configureTestingModule({providers:[provideRouter([]),provideHttpClient(withInterceptors([apiInterceptor])),provideHttpClientTesting()]});const http=TestBed.inject(HttpTestingController);const svc=TestBed.inject(MoneyOperationService);
  svc.start('deposit',{amount:1,description:null},'11111111-1111-1111-1111-111111111111').subscribe();http.expectOne('/api/auth/me').flush({userId:'11111111-1111-1111-1111-111111111111'});http.expectOne('/api/auth/csrf').flush({token:'csrf-token'});const req=http.expectOne('/api/wallet/deposit');expect(req.request.headers.get('X-Expected-User-Id')).toBe('11111111-1111-1111-1111-111111111111');expect(req.request.headers.get('X-CSRF-TOKEN')).toBe('csrf-token');expect(req.request.headers.get('Idempotency-Key')).toBeTruthy();req.flush({referenceNumber:'TXN',type:'Deposit',status:'Completed',amount:1,currencyCode:'EGP',balanceAfter:1,description:null,createdAt:'2026-01-01'},{status:201,statusText:'Created'});http.verify();sessionStorage.clear();
 });
});
