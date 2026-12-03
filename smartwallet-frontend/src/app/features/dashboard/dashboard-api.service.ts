import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE } from '../../core/api/api.config';
export interface Wallet { availableBalance:number; currencyCode:string; status:string; updatedAt:string; }
export interface Transaction { referenceNumber:string; type:string; status:string; direction:string; amount:number; currencyCode:string; balanceAfter:number|null; counterparty:string|null; description:string|null; createdAt:string; }
export interface TransactionPage { items:Transaction[]; page:number; pageSize:number; totalCount:number; totalPages:number; }
@Injectable({providedIn:'root'})
export class DashboardApiService {
 private http=inject(HttpClient);
 wallet(){return this.http.get<Wallet>(`${API_BASE}/wallet/me`);}
 recent(){return this.http.get<TransactionPage>(`${API_BASE}/wallet/transactions`,{params:{page:1,pageSize:5}});}
}
