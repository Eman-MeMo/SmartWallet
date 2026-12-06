import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { DetailsComponent } from './details.component';
import { TransactionsApiService } from './transactions-api.service';

describe('Transaction details unavailable',()=>{
 it('shows the same safe message for any 404 and never displays transaction details',()=>{
  const api=jasmine.createSpyObj('TransactionsApiService',['details']);
  api.details.and.returnValue(throwError(()=>new HttpErrorResponse({status:404})));
  const router=jasmine.createSpyObj('Router',['createUrlTree','serializeUrl'],{events:of()});
  TestBed.configureTestingModule({imports:[DetailsComponent],providers:[{provide:ActivatedRoute,useValue:{snapshot:{queryParams:{}},paramMap:of(convertToParamMap({referenceNumber:'UNKNOWN'}))}},{provide:Router,useValue:router},{provide:TransactionsApiService,useValue:api}]});
  const fixture=TestBed.createComponent(DetailsComponent);fixture.detectChanges();
  expect(api.details).toHaveBeenCalledWith('UNKNOWN');
  expect(fixture.nativeElement.querySelector('[role="alert"]').textContent).toContain('Transaction unavailable.');
  expect(fixture.componentInstance.detail).toBeNull();
  expect(fixture.nativeElement.querySelector('dl')).toBeNull();
 });
});
