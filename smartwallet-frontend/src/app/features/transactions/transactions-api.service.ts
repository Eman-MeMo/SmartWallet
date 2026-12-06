import { HttpClient, HttpParams, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { parse } from 'lossless-json';
import { catchError, map, throwError } from 'rxjs';
import { API_BASE } from '../../core/api/api.config';
export interface Transaction { referenceNumber:string; type:string; status:string; direction:string; amount:string; currencyCode:string; balanceAfter:string|null; counterparty:string|null; description:string|null; createdAt:string; }
export interface TransactionDetails extends Transaction {processedAt:string|null;}
export interface TransactionPage {items:Transaction[];page:number;pageSize:number;totalCount:number;totalPages:number;}
export interface HistoryQuery { type:string;status:string;from:string;to:string;page:number;pageSize:number; }
export function formatDecimal(value:string):string {if(!/^-?\d+(?:\.\d+)?$/.test(value))return '—';const neg=value.startsWith('-');const [whole,fraction='']= (neg?value.slice(1):value).split('.');return (neg?'-':'')+whole.replace(/\B(?=(\d{3})+(?!\d))/g,',')+'.'+fraction.padEnd(2,'0');}
function readTransaction(raw:unknown):Transaction { const t=raw as Record<string,unknown>;if(!t || typeof t['amount']!=='string' || !/^-?\d+(?:\.\d+)?$/.test(t['amount']) || (t['balanceAfter']!==null && (typeof t['balanceAfter']!=='string' || !/^-?\d+(?:\.\d+)?$/.test(t['balanceAfter'] as string)))) throw new Error('Invalid transaction response');return t as unknown as Transaction; }
function apiError(error:unknown) { if (error instanceof HttpErrorResponse && typeof error.error === 'string') { try { return throwError(() => new HttpErrorResponse({error:JSON.parse(error.error),headers:error.headers,status:error.status,statusText:error.statusText,url:error.url ?? undefined})); } catch { /* Keep the original error when its body is not JSON. */ } } return throwError(() => error); }
function parseJson(text:string):unknown {return parse(text,undefined,{parseNumber:(n:string)=>n});}
function count(value:unknown,max:number):number {if(typeof value!=='string'|| !/^\d+$/.test(value))throw new Error('Invalid pagination response');const n=Number(value);if(!Number.isSafeInteger(n)||n<0||n>max)throw new Error('Invalid pagination response');return n;}
@Injectable({providedIn:'root'}) export class TransactionsApiService {
 private http=inject(HttpClient);
 list(q:HistoryQuery){let params=new HttpParams().set('page',q.page).set('pageSize',q.pageSize);for(const key of ['type','status','from','to'] as const)if(q[key])params=params.set(key,q[key]);return this.http.get(`${API_BASE}/wallet/transactions`,{params,responseType:'text'}).pipe(map(text=>{const x=parseJson(text) as Record<string,unknown>;if(!Array.isArray(x['items']))throw new Error('Invalid history response');return {items:x['items'].map(readTransaction),page:count(x['page'],100000),pageSize:count(x['pageSize'],100),totalCount:count(x['totalCount'],2147483647),totalPages:count(x['totalPages'],2147483647)} as TransactionPage;}),catchError(apiError));}
 details(reference:string){return this.http.get(`${API_BASE}/wallet/transactions/${encodeURIComponent(reference)}`,{responseType:'text'}).pipe(map(text=>readTransaction(parseJson(text)) as TransactionDetails),catchError(apiError));}
}

