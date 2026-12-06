import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { SessionStore } from '../../core/auth/session-store.service';
import { OperationPageComponent } from './operation-page.component';
describe('Operation page',()=>{
 let http:HttpTestingController;
 beforeEach(()=>{sessionStorage.clear();TestBed.configureTestingModule({imports:[OperationPageComponent],providers:[provideHttpClient(),provideHttpClientTesting(),provideRouter([]),{provide:ActivatedRoute,useValue:{snapshot:{data:{operation:'deposit'}}}}]});http=TestBed.inject(HttpTestingController);});
 afterEach(()=>{http.verify();sessionStorage.clear();});
 it('refreshes both wallet and history after confirmation even when one refresh fails',()=>{
  TestBed.inject(SessionStore).setUser('11111111-1111-1111-1111-111111111111');const f=TestBed.createComponent(OperationPageComponent);f.detectChanges();http.expectOne('/api/wallet/me').flush({availableBalance:10,currencyCode:'EGP',status:'Active',updatedAt:'2026-01-01'});http.expectOne('/api/auth/me').flush({userId:'11111111-1111-1111-1111-111111111111'});f.detectChanges();
  f.componentInstance.form.controls.amount.setValue('5');f.componentInstance.review();f.componentInstance.submit();http.expectOne('/api/auth/me').flush({userId:'11111111-1111-1111-1111-111111111111'});http.expectOne('/api/wallet/deposit').flush({referenceNumber:'TXN-1',type:'Deposit',status:'Completed',amount:5,currencyCode:'EGP',balanceAfter:15,description:null,createdAt:'2026-01-01'},{status:201,statusText:'Created'});
  const wallet=http.expectOne('/api/wallet/me');const history=http.expectOne(r=>r.url==='/api/wallet/transactions');wallet.flush({},{status:500,statusText:'Error'});history.flush(JSON.stringify({items:[],page:1,pageSize:5,totalCount:0,totalPages:0}));expect(f.componentInstance.refreshError).toBeTrue();expect(f.componentInstance.outcome?.kind).toBe('completed');
 });
});
