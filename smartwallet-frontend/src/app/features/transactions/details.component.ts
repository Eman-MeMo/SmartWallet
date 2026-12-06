import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { DatePipe, NgIf } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { Subscription, catchError, of, switchMap, tap } from 'rxjs';
import { ApiErrorService } from '../../core/api/api-error.service';
import { TransactionDetails, TransactionsApiService, formatDecimal } from './transactions-api.service';
@Component({selector:'app-transaction-details',standalone:true,imports:[DatePipe,NgIf,RouterLink],templateUrl:'./details.component.html',styleUrl:'./transactions.scss'})
export class DetailsComponent implements OnInit,OnDestroy {private route=inject(ActivatedRoute);private api=inject(TransactionsApiService);private errors=inject(ApiErrorService);private sub=new Subscription();detail:TransactionDetails|null=null;loading=true;error='';readonly fmt=formatDecimal;readonly query=this.route.snapshot.queryParams;
 ngOnInit():void {this.load();} load():void {this.sub.unsubscribe();this.sub=this.route.paramMap.pipe(tap(()=>{this.loading=true;this.error='';this.detail=null;}),switchMap(params=>this.api.details(params.get('referenceNumber')||'').pipe(catchError((e:unknown)=>{this.error=e instanceof HttpErrorResponse?(e.status===404?'Transaction unavailable.':this.errors.normalize(e).message):'Unable to read transaction details.';return of(null);}))),tap(()=>this.loading=false)).subscribe(x=>this.detail=x);}
 label(type:string,direction:string):string{return type==='Transfer'?(direction==='Debit'?'Transfer sent':direction==='Credit'?'Transfer received':'Transfer'):type;} sign(direction:string):string{return direction==='Credit'?'+':direction==='Debit'?'−':'';} ngOnDestroy():void {this.sub.unsubscribe();}}
