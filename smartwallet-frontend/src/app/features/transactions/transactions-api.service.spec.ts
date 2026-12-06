import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TransactionsApiService, formatDecimal } from './transactions-api.service';

describe('Transactions API', () => {
 let api:TransactionsApiService; let http:HttpTestingController;
 const query={page:1,pageSize:20,type:'',status:'',from:'',to:''};
 const response='{"items":[{"referenceNumber":"T1","type":"Transfer","status":"Completed","direction":"Credit","amount":9007199254740993.1234,"currencyCode":"EGP","balanceAfter":99999999999999999999.0001,"counterparty":null,"description":null,"createdAt":"2026-12-05T00:00:00Z"}],"page":1,"pageSize":20,"totalCount":1,"totalPages":1}';
 beforeEach(()=>{TestBed.configureTestingModule({providers:[provideHttpClient(),provideHttpClientTesting()]}); api=TestBed.inject(TransactionsApiService);http=TestBed.inject(HttpTestingController);});
 afterEach(()=>http.verify());
 it('preserves large decimals and fractional precision without converting them to floating point',()=>{api.list(query).subscribe(p=>{expect(p.items[0].amount).toBe('9007199254740993.1234');expect(formatDecimal(p.items[0].amount)).toBe('9,007,199,254,740,993.1234');expect(formatDecimal(p.items[0].balanceAfter!)).toBe('99,999,999,999,999,999,999.0001');});const req=http.expectOne(r=>r.url==='/api/wallet/transactions');expect(req.request.responseType).toBe('text');req.flush(response);});
 it('sends each independent filter and combined UTC date boundaries with server-side pagination',()=>{for(const q of [{...query,type:'Transfer'},{...query,status:'Completed'},{...query,from:'2026-12-01'},{...query,to:'2026-12-02'},{...query,type:'Transfer',status:'Completed',from:'2026-12-01',to:'2026-12-02',page:2,pageSize:100}]){api.list(q).subscribe();const req=http.expectOne(r=>r.url==='/api/wallet/transactions');for(const k of ['type','status','from','to'] as const)expect(req.request.params.get(k)).toBe(q[k]||null);expect(req.request.params.get('page')).toBe(String(q.page));expect(req.request.params.get('pageSize')).toBe(String(q.pageSize));req.flush(response);}});
 it('requests only the selected transaction detail and preserves decimal text',()=>{api.details('T/1').subscribe(t=>expect(t.amount).toBe('9007199254740993.1234'));const req=http.expectOne('/api/wallet/transactions/T%2F1');expect(req.request.responseType).toBe('text');req.flush(response.slice(response.indexOf('[')+1,response.indexOf(']')));});
 it('surfaces unauthorized and not found responses',()=>{for(const status of [401,404]){api.details('T1').subscribe({next:()=>fail('expected error'),error:e=>expect(e.status).toBe(status)});http.expectOne('/api/wallet/transactions/T1').flush('',{status,statusText:'Error'});}});
 it('formats decimals without rounding',()=>{expect(formatDecimal('0.1')).toBe('0.10');expect(formatDecimal('1000.001')).toBe('1,000.001');expect(formatDecimal('12e5')).toBe('—');});
});
