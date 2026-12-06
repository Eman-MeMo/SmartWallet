import { TestBed } from '@angular/core/testing';
import { HttpHeaders, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { MoneyOperationService, Outcome, PendingOperation } from './money-operation.service';

describe('Financial operations',()=>{
 let service:MoneyOperationService;let http:HttpTestingController;
 const user='11111111-1111-1111-1111-111111111111';
 const body={amount:10,description:null};
 const result={referenceNumber:'TXN-1',type:'Deposit',status:'Completed',amount:10,currencyCode:'EGP',balanceAfter:10,description:null,createdAt:'2026-01-01T00:00:00Z'};
 beforeEach(()=>{sessionStorage.clear();TestBed.configureTestingModule({providers:[provideHttpClient(),provideHttpClientTesting()]});service=TestBed.inject(MoneyOperationService);http=TestBed.inject(HttpTestingController);});
 afterEach(()=>{http.verify();sessionStorage.clear();});
 it('preserves exact key and body through network failure, failed retry and replay',()=>{
  let outcome:Outcome|undefined;service.start('deposit',body,user).subscribe(x=>outcome=x);http.expectOne('/api/auth/me').flush({userId:user});
  const first=http.expectOne('/api/wallet/deposit');const key=first.request.headers.get('Idempotency-Key');expect(key).toBeTruthy();expect(first.request.headers.get('X-Expected-User-Id')).toBe(user);first.error(new ProgressEvent('error'));expect(outcome?.kind).toBe('unknown');
  let pending:PendingOperation|null=null;service.restore('deposit',user).subscribe(x=>pending=x);http.expectOne('/api/auth/me').flush({userId:user});expect(pending).not.toBeNull();
  let blocked=false;service.start('deposit',body,user).subscribe({error:()=>blocked=true});http.expectOne('/api/auth/me').flush({userId:user});expect(blocked).toBeTrue();http.expectNone('/api/wallet/deposit');
  service.retry(pending!).subscribe(x=>outcome=x);http.expectOne('/api/auth/me').flush({userId:user});let retry=http.expectOne('/api/wallet/deposit');expect(retry.request.headers.get('Idempotency-Key')).toBe(key);expect(retry.request.body).toEqual(body);retry.flush({detail:'Insufficient balance.'},{status:422,statusText:'Unprocessable'});expect(outcome?.kind).toBe('unknown');
  service.retry(pending!).subscribe(x=>outcome=x);http.expectOne('/api/auth/me').flush({userId:user});retry=http.expectOne('/api/wallet/deposit');expect(retry.request.headers.get('Idempotency-Key')).toBe(key);retry.flush(result,{status:200,statusText:'OK',headers:new HttpHeaders({'Idempotent-Replayed':'true'})});expect(outcome?.kind).toBe('completed');let restored:PendingOperation|null=null;service.restore('deposit',user).subscribe(x=>restored=x);http.expectOne('/api/auth/me').flush({userId:user});expect(restored).toBeNull();
 });
 it('does not retry an operation under a different authenticated user',()=>{
  let pending:PendingOperation|null=null;service.start('deposit',body,user).subscribe();http.expectOne('/api/auth/me').flush({userId:user});http.expectOne('/api/wallet/deposit').error(new ProgressEvent('error'));service.restore('deposit',user).subscribe(x=>pending=x);http.expectOne('/api/auth/me').flush({userId:user});let rejected=false;service.retry(pending!).subscribe({error:()=>rejected=true});http.expectOne('/api/auth/me').flush({userId:'22222222-2222-2222-2222-222222222222'});expect(rejected).toBeTrue();http.expectNone('/api/wallet/deposit');
 });
 it('does not start a new operation if the account changes after the page is opened',()=>{
  let rejected=false;service.start('deposit',body,user).subscribe({error:()=>rejected=true});
  http.expectOne('/api/auth/me').flush({userId:'22222222-2222-2222-2222-222222222222'});
  expect(rejected).toBeTrue();http.expectNone('/api/wallet/deposit');
 });
 it('rejects a confirmed business failure but retains ambiguous responses',()=>{
  let o:Outcome|undefined;service.start('withdraw',body,user).subscribe(x=>o=x);http.expectOne('/api/auth/me').flush({userId:user});http.expectOne('/api/wallet/withdraw').flush({detail:'Insufficient balance.'},{status:422,statusText:'Unprocessable'});expect(o?.kind).toBe('rejected');
  service.start('withdraw',body,user).subscribe(x=>o=x);http.expectOne('/api/auth/me').flush({userId:user});http.expectOne('/api/wallet/withdraw').flush({detail:'CSRF failed'},{status:400,statusText:'Bad Request'});expect(o?.kind).toBe('unknown');
 });
 it('blocks double submissions and retains pending on a 401 or 429 retry',()=>{
  service.start('deposit',body,user).subscribe();let blocked=false;service.start('deposit',body,user).subscribe({error:()=>blocked=true});expect(blocked).toBeTrue();http.expectOne('/api/auth/me').flush({userId:user});http.expectOne('/api/wallet/deposit').error(new ProgressEvent('error'));let pending:PendingOperation|null=null;service.restore('deposit',user).subscribe(x=>pending=x);http.expectOne('/api/auth/me').flush({userId:user});
  for(const status of [401,429]){let o:Outcome|undefined;service.retry(pending!).subscribe(x=>o=x);http.expectOne('/api/auth/me').flush({userId:user});http.expectOne('/api/wallet/deposit').flush({},{status,statusText:'Error'});expect(o?.kind).toBe('unknown');}
 });
 it('retains a malformed success response as unknown',()=>{let o:Outcome|undefined;service.start('deposit',body,user).subscribe(x=>o=x);http.expectOne('/api/auth/me').flush({userId:user});http.expectOne('/api/wallet/deposit').flush({referenceNumber:'x'},{status:201,statusText:'Created'});expect(o?.kind).toBe('unknown');});
});
