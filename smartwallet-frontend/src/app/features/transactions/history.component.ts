import { Component, OnInit, OnDestroy, inject } from '@angular/core';
import { DatePipe, NgFor, NgIf } from '@angular/common';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subject, Subscription, catchError, of, switchMap, tap } from 'rxjs';
import { HttpErrorResponse } from '@angular/common/http';
import { ApiErrorService } from '../../core/api/api-error.service';
import { TransactionsApiService, HistoryQuery, TransactionPage, formatDecimal } from './transactions-api.service';
@Component({selector:'app-history',standalone:true,imports:[DatePipe,NgFor,NgIf,ReactiveFormsModule,RouterLink],templateUrl:'./history.component.html',styleUrl:'./transactions.scss'})
export class HistoryComponent implements OnInit,OnDestroy {
 private fb=inject(FormBuilder).nonNullable;private route=inject(ActivatedRoute);private router=inject(Router);private api=inject(TransactionsApiService);private errors=inject(ApiErrorService);private reload$=new Subject<HistoryQuery>();private sub=new Subscription();
 readonly types=['Deposit','Withdrawal','Transfer'];readonly statuses=['Pending','Processing','Completed','Failed','Cancelled','Reversed'];readonly sizes=[10,20,50,100];readonly fmt=formatDecimal;
 form=this.fb.group({type:'',status:'',from:'',to:'',pageSize:'20'}); page:TransactionPage|null=null;loading=true;error='';validation=''; query:HistoryQuery={type:'',status:'',from:'',to:'',page:1,pageSize:20};
 ngOnInit():void {this.sub.add(this.reload$.pipe(tap(()=>{this.loading=true;this.error='';this.page=null;}),switchMap(q=>this.api.list(q).pipe(catchError((err:unknown)=>{this.error=err instanceof HttpErrorResponse ? this.errors.normalize(err).message:'Unable to read transactions. Please try again.';return of(null);}))),tap(()=>this.loading=false)).subscribe(p=>this.page=p));this.sub.add(this.route.queryParamMap.subscribe(p=>{const page=Number(p.get('page')||1),size=Number(p.get('pageSize')||20);this.query={type:p.get('type')||'',status:p.get('status')||'',from:p.get('from')||'',to:p.get('to')||'',page:Number.isInteger(page)&&page>=1&&page<=100000?page:1,pageSize:Number.isInteger(size)&&size>=1&&size<=100?size:20};this.form.patchValue({...this.query,pageSize:String(this.query.pageSize)},{emitEvent:false});this.reload$.next(this.query);})); }
 apply():void {const v=this.form.getRawValue();this.validation='';if(v.from && v.to && v.from>=v.to){this.validation='The exclusive end date must be later than the start date.';return;}this.navigate({...v,page:1,pageSize:Number(v.pageSize)});}
 changeSize():void {this.apply();}
 clear():void {this.form.reset({type:'',status:'',from:'',to:'',pageSize:'20'});this.apply();}
 navigate(q:HistoryQuery):void {this.router.navigate([], {relativeTo:this.route,queryParams:{type:q.type||null,status:q.status||null,from:q.from||null,to:q.to||null,page:q.page,pageSize:q.pageSize}});}
 go(page:number):void {if(page>=1&&page<=100000)this.navigate({...this.query,page});}
 retry():void {this.reload$.next(this.query);}
 label(type:string,direction:string):string {return type==='Transfer'?(direction==='Debit'?'Transfer sent':direction==='Credit'?'Transfer received':'Transfer'):type;}
 sign(direction:string):string {return direction==='Credit'?'+':direction==='Debit'?'−':'';}
 ngOnDestroy():void {this.sub.unsubscribe();this.reload$.complete();}
}
