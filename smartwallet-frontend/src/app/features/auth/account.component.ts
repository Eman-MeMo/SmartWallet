import { Component, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { SessionService } from '../../core/auth/session.service';
import { ApiErrorService } from '../../core/api/api-error.service';
@Component({selector:'app-account',standalone:true,imports:[RouterLink],template:`<div class="auth-page"><aside class="auth-aside"><div class="brand"><span>S</span> SmartWallet</div><div class="aside-copy"><p class="overline">WELCOME BACK</p><h1>Good to have<br><em>you here.</em></h1></div></aside><main class="auth-main"><div class="form-wrap"><p class="eyebrow">YOUR ACCOUNT</p><h2>You're signed in</h2><p class="subtitle">Your secure session is active.</p>@if(error){<div class="alert" role="alert">{{error}}</div>}<p><a routerLink="/dashboard" class="text-link">Back to dashboard</a></p><p class="hint">Signing out ends all active sessions for this account.</p><button class="primary" (click)="logout()" [disabled]="pending">{{pending ? 'Signing out…' : 'Sign out'}} <span aria-hidden="true">→</span></button></div></main></div>`,styleUrl:'./auth.scss'})
export class AccountComponent {
 private session=inject(SessionService); private router=inject(Router);private errors=inject(ApiErrorService);pending=false;error='';
 logout():void {if(this.pending)return;this.pending=true;this.error='';this.session.logout().subscribe({next:()=>{this.pending=false;this.router.navigate(['/login']);},error:(e:HttpErrorResponse)=>{this.pending=false;this.error=this.errors.normalize(e).message;}});}
}
