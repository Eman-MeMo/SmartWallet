import { Component, OnInit, inject } from '@angular/core';
import { DatePipe, DecimalPipe, NgIf, NgFor } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Router, RouterLink } from '@angular/router';
import { DashboardApiService, Transaction, Wallet } from './dashboard-api.service';
import { formatDecimal } from '../transactions/transactions-api.service';
import { ApiErrorService } from '../../core/api/api-error.service';
import { SessionService } from '../../core/auth/session.service';
@Component({selector:'app-dashboard',standalone:true,imports:[RouterLink,DatePipe,DecimalPipe,NgIf,NgFor],templateUrl:'./dashboard.component.html',styleUrl:'./dashboard.component.scss'})
export class DashboardComponent implements OnInit {
 private api=inject(DashboardApiService); private errors=inject(ApiErrorService); private session=inject(SessionService); private router=inject(Router);
 readonly formatDecimal=formatDecimal;
 wallet:Wallet|null=null; transactions:Transaction[]=[]; walletLoading=true; historyLoading=true; walletError=''; historyError=''; logoutError=''; signingOut=false;
 trackTransaction(_index:number, tx:Transaction):string { return tx.referenceNumber; }
 ngOnInit():void{this.loadWallet();this.loadHistory();}
 loadWallet():void {this.walletLoading=true;this.walletError='';this.api.wallet().subscribe({next:value=>{this.wallet=value;this.walletLoading=false;},error:(e:HttpErrorResponse)=>{this.wallet=null;this.walletLoading=false;this.walletError=this.errors.normalize(e).message;}});}
 loadHistory():void {this.historyLoading=true;this.historyError='';this.api.recent().subscribe({next:value=>{this.transactions=value.items;this.historyLoading=false;},error:(e:HttpErrorResponse)=>{this.historyLoading=false;this.historyError=this.errors.normalize(e).message;}});}
 logout():void {if(this.signingOut)return;this.signingOut=true;this.logoutError='';this.session.logout().subscribe({next:()=>{this.signingOut=false;this.router.navigate(['/login']);},error:(e:HttpErrorResponse)=>{this.signingOut=false;this.logoutError=this.errors.normalize(e).message;}});}
}
