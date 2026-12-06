import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { DashboardComponent } from './dashboard.component';
describe('Dashboard',()=>{
 let http:HttpTestingController;
 beforeEach(()=>{TestBed.configureTestingModule({imports:[DashboardComponent],providers:[provideRouter([]),provideHttpClient(),provideHttpClientTesting()]});http=TestBed.inject(HttpTestingController);});
 afterEach(()=>http.verify());
 it('renders backend balance and transactions',()=>{const fixture=TestBed.createComponent(DashboardComponent);fixture.detectChanges();http.expectOne('/api/wallet/me').flush({availableBalance:1234.5,currencyCode:'EGP',status:'Active',updatedAt:'2026-12-03T10:00:00Z'});const req=http.expectOne(r=>r.url==='/api/wallet/transactions');expect(req.request.params.get('pageSize')).toBe('5');req.flush(JSON.stringify({items:[{referenceNumber:'TXN-1',type:'Deposit',status:'Completed',direction:'Credit',amount:10,currencyCode:'EGP',balanceAfter:1234.5,counterparty:null,description:null,createdAt:'2026-12-03T10:00:00Z'}],page:1,pageSize:5,totalCount:1,totalPages:1}));fixture.detectChanges();expect(fixture.nativeElement.textContent).toContain('1,234.50');expect(fixture.nativeElement.textContent).toContain('TXN-1');});
 it('shows empty activity and retries a failed wallet request',()=>{const fixture=TestBed.createComponent(DashboardComponent);fixture.detectChanges();http.expectOne('/api/wallet/me').flush({},{status:500,statusText:'Error'});http.expectOne(r=>r.url==='/api/wallet/transactions').flush(JSON.stringify({items:[],page:1,pageSize:5,totalCount:0,totalPages:0}));fixture.detectChanges();expect(fixture.nativeElement.textContent).toContain('Balance unavailable');expect(fixture.nativeElement.textContent).toContain('No transactions yet');fixture.componentInstance.loadWallet();http.expectOne('/api/wallet/me').flush({availableBalance:0,currencyCode:'EGP',status:'Active',updatedAt:'2026-12-03T10:00:00Z'});fixture.detectChanges();expect(fixture.nativeElement.textContent).toContain('0.00');});
});
