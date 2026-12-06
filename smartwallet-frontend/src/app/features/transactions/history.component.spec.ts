import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { BehaviorSubject, of, throwError } from 'rxjs';
import { HttpErrorResponse } from '@angular/common/http';
import { HistoryComponent } from './history.component';
import { DetailsComponent } from './details.component';
import { TransactionsApiService } from './transactions-api.service';

describe('Transaction history',()=>{
 let params:BehaviorSubject<any>;let api:jasmine.SpyObj<TransactionsApiService>;let router:jasmine.SpyObj<Router>;
 beforeEach(()=>{params=new BehaviorSubject(convertToParamMap({type:'Transfer',page:'2',pageSize:'20'}));api=jasmine.createSpyObj('TransactionsApiService',['list','details']);router=jasmine.createSpyObj('Router',['navigate','createUrlTree','serializeUrl'],{events:of()});api.list.and.returnValue(of({items:[],page:2,pageSize:20,totalCount:1,totalPages:1}));TestBed.configureTestingModule({imports:[HistoryComponent],providers:[{provide:ActivatedRoute,useValue:{queryParamMap:params}},{provide:Router,useValue:router},{provide:TransactionsApiService,useValue:api}]});});
 it('restores filters and shows an out-of-range page with a first-page action',()=>{const f=TestBed.createComponent(HistoryComponent);f.detectChanges();expect(f.componentInstance.query.type).toBe('Transfer');expect(f.nativeElement.textContent).toContain('No transactions on this page');f.componentInstance.go(1);expect(router.navigate).toHaveBeenCalledWith([],jasmine.objectContaining({queryParams:jasmine.objectContaining({page:1,type:'Transfer'})}));});
 it('resets the page on filter and page-size changes and rejects invalid boundaries',()=>{const f=TestBed.createComponent(HistoryComponent);f.detectChanges();f.componentInstance.form.patchValue({from:'2026-12-01',to:'2026-12-02',pageSize:'100'});f.componentInstance.apply();expect(router.navigate).toHaveBeenCalledWith([],jasmine.objectContaining({queryParams:jasmine.objectContaining({page:1,pageSize:100,from:'2026-12-01',to:'2026-12-02'})}));router.navigate.calls.reset();f.componentInstance.form.patchValue({to:'2026-12-01'});f.componentInstance.apply();expect(router.navigate).not.toHaveBeenCalled();expect(f.componentInstance.validation).toContain('later');});
 it('distinguishes transfer directions without guessing unknown directions',()=>{const f=TestBed.createComponent(HistoryComponent);expect(f.componentInstance.label('Transfer','Debit')).toBe('Transfer sent');expect(f.componentInstance.label('Transfer','Credit')).toBe('Transfer received');expect(f.componentInstance.label('Transfer','unknown')).toBe('Transfer');expect(f.componentInstance.sign('unknown')).toBe('');});
 it('shows backend connection failures and permits retry',()=>{api.list.and.returnValue(throwError(()=>new HttpErrorResponse({status:0})));const f=TestBed.createComponent(HistoryComponent);f.detectChanges();expect(f.nativeElement.textContent).toContain('Unable to connect');f.componentInstance.retry();expect(api.list).toHaveBeenCalledTimes(2);});
});
