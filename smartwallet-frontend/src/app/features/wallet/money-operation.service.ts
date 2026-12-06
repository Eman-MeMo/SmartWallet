import { HttpClient, HttpErrorResponse, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, defer, finalize, map, of, switchMap, throwError } from 'rxjs';
import { API_BASE } from '../../core/api/api.config';
export type OperationType = 'deposit' | 'withdraw' | 'transfer';
export interface MoneyPayload { amount:number; description:string|null; recipientEmail?:string; }
export interface PendingOperation { version:1; userId:string; type:OperationType; key:string; payload:MoneyPayload; uncertain:boolean; }
export interface MoneyResult { referenceNumber:string; type:string; status:string; amount:number; currencyCode:string; balanceAfter:number; description:string|null; createdAt:string; }
export type Outcome = {kind:'completed'; result:MoneyResult; replayed:boolean} | {kind:'rejected'; message:string} | {kind:'unknown'; message:string};
@Injectable({providedIn:'root'})
export class MoneyOperationService {
 private http=inject(HttpClient); private busy=new Set<OperationType>();
 private storageKey(userId:string,type:OperationType):string {return `smartwallet.pending.v1.${userId}.${type}`;}
 private read(userId:string,type:OperationType):PendingOperation|null {
   const raw=sessionStorage.getItem(this.storageKey(userId,type)); if(raw===null)return null;
   let p:PendingOperation; try {p=JSON.parse(raw);} catch {throw new Error('Pending operation data is unreadable. Do not create a replacement operation.');}
   if(p?.version!==1 || p.userId!==userId || p.type!==type || !p.key || !p.payload || typeof p.payload.amount!=='number') throw new Error('Pending operation data is invalid. Do not create a replacement operation.');
   return p;
 }
 private identity():Observable<string> {return this.http.get<{userId:string}>(`${API_BASE}/auth/me`).pipe(map(x=>{if(!x.userId)throw new Error('Unable to verify the signed-in account.');return x.userId;}));}
 restore(type:OperationType,expectedUserId:string):Observable<PendingOperation|null>{return this.identity().pipe(map(id=>{if(id!==expectedUserId)throw new Error('The signed-in account changed.');return this.read(id,type);}));}
 start(type:OperationType,payload:MoneyPayload,expectedUserId:string):Observable<Outcome>{
  return defer(()=>{if(this.busy.has(type))return throwError(()=>new Error('Operation already in progress.'));this.busy.add(type);
   return this.identity().pipe(switchMap(userId=>{
    if(userId!==expectedUserId)throw new Error('The signed-in account changed.');
    if(this.read(userId,type))throw new Error('An operation of this type is already pending.');
    const pending:PendingOperation={version:1,userId,type,key:crypto.randomUUID(),payload:{...payload},uncertain:false};
    sessionStorage.setItem(this.storageKey(userId,type),JSON.stringify(pending));
    return this.send(pending,false);
   }),finalize(()=>this.busy.delete(type)));
  });
 }
 retry(expected:PendingOperation):Observable<Outcome>{
  return defer(()=>{if(this.busy.has(expected.type))return throwError(()=>new Error('Operation already in progress.'));this.busy.add(expected.type);
   return this.identity().pipe(switchMap(userId=>{
    if(userId!==expected.userId)throw new Error('The signed-in account changed. Sign in to the original account to retry.');
    const stored=this.read(userId,expected.type);if(!stored || stored.key!==expected.key || JSON.stringify(stored.payload)!==JSON.stringify(expected.payload))throw new Error('The pending operation could not be verified.');
    return this.send(stored,true);
   }),finalize(()=>this.busy.delete(expected.type)));
  });
 }
 private send(p:PendingOperation,wasUncertain:boolean):Observable<Outcome>{
  // Persist uncertainty before dispatch: a reload or navigation can interrupt the response.
  const saved={...p,uncertain:true};sessionStorage.setItem(this.storageKey(p.userId,p.type),JSON.stringify(saved));
  return this.http.post<MoneyResult>(`${API_BASE}/wallet/${p.type}`,p.payload,{observe:'response',headers:{'Idempotency-Key':p.key,'X-Expected-User-Id':p.userId}}).pipe(
   map((response:HttpResponse<MoneyResult>):Outcome=>{
    const body=response.body;
    const expectedType = p.type === 'withdraw' ? 'Withdrawal' : p.type === 'deposit' ? 'Deposit' : 'Transfer';
    if(!body || !body.referenceNumber || !body.currencyCode || body.status !== 'Completed' || body.type !== expectedType || body.amount !== p.payload.amount || typeof body.balanceAfter!=='number' || (response.status !== 201 && !(response.status === 200 && response.headers.get('Idempotent-Replayed') === 'true'))) return {kind:'unknown',message:'The response could not be confirmed. This operation may have completed.'};
    sessionStorage.removeItem(this.storageKey(p.userId,p.type));
    return {kind:'completed',result:body,replayed:response.headers.get('Idempotent-Replayed')==='true'};
   }),
   catchError((error:unknown)=>{
    const http=error instanceof HttpErrorResponse ? error : null;
    const detail=http?.error?.detail;
    const knownBusinessErrors = ['Insufficient balance.', 'Wallet was not found.', 'Recipient was not found or cannot receive transfers.', 'You cannot transfer money to yourself.', 'Transfers are only allowed between wallets with the same currency.', 'Wallet is frozen and cannot be used for this operation.', 'Wallet is suspended and cannot be used for this operation.', 'Wallet is closed and cannot be used for this operation.', 'A valid recipient email is required.', 'Description cannot exceed 250 characters.', 'Amount must be greater than zero.', 'Amount cannot have more than 2 decimal places.', 'Amount cannot exceed 1000000 per operation.'];
    const definite=!wasUncertain && http && [400,404,422].includes(http.status) && typeof detail==='string' && knownBusinessErrors.includes(detail);
    if(definite){sessionStorage.removeItem(this.storageKey(p.userId,p.type));return of({kind:'rejected',message:detail} as Outcome);}
    return of({kind:'unknown',message:'We could not confirm the result. This operation may have completed. Retry only this same operation.'} as Outcome);
   }));
 }
}
