import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE } from '../../core/api/api.config';
export interface Wallet { availableBalance:number; currencyCode:string; status:string; updatedAt:string; }
import { TransactionsApiService } from '../transactions/transactions-api.service';
export type { Transaction, TransactionPage } from '../transactions/transactions-api.service';
@Injectable({providedIn:'root'})
export class DashboardApiService {
 private http=inject(HttpClient); private transactions=inject(TransactionsApiService);
 wallet(){return this.http.get<Wallet>(`${API_BASE}/wallet/me`);}
 recent(){return this.transactions.list({page:1,pageSize:5,type:'',status:'',from:'',to:''});}
}
