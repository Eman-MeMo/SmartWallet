import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, defer, finalize, map, of, shareReplay, switchMap, tap, throwError } from 'rxjs';
import { API_BASE } from '../api/api.config';
import { CsrfService } from './csrf.service';
import { SessionStore } from './session-store.service';
@Injectable({providedIn:'root'})
export class SessionService {
 private http=inject(HttpClient); private csrf=inject(CsrfService); readonly store=inject(SessionStore);
 private check$: Observable<boolean> | null = null;
 login(email:string,password:string):Observable<void> {
   return this.http.post<void>(`${API_BASE}/auth/login`,{email:email.trim(),password}).pipe(
     switchMap(()=>{this.store.clear();this.csrf.clear();return this.csrf.getToken();}),
     switchMap(()=>this.http.get<{userId:string}>(`${API_BASE}/auth/me`)),
     tap(user=>this.store.setUser(user.userId)), map(()=>undefined));
 }
 check():Observable<boolean> {
   if(this.store.userId()) return of(true);
   if(!this.check$){
     const request=defer(()=>this.http.get<{userId:string}>(`${API_BASE}/auth/me`)).pipe(
       tap(user=>this.store.setUser(user.userId)),map(()=>true),
       catchError((error:HttpErrorResponse)=>error.status===401 ? of(false) : throwError(()=>error)),
       finalize(()=>{if(this.check$===request)this.check$=null;}),shareReplay({bufferSize:1,refCount:false}));
     this.check$=request;
   }
   return this.check$;
 }
 changePassword(currentPassword:string,newPassword:string,confirmPassword:string):Observable<void> {
   return this.http.post<{message:string}>(`${API_BASE}/auth/change-password`,{currentPassword,newPassword,confirmPassword}).pipe(tap(()=>{this.store.clear();this.csrf.clear();}),map(()=>undefined));
 }
 logout():Observable<void> { return this.http.post<void>(`${API_BASE}/auth/logout`,{}).pipe(tap(()=>{this.store.clear();this.csrf.clear();})); }
}
