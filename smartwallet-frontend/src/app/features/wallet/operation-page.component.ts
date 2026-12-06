import { Component, OnInit, inject } from '@angular/core';
import { NgIf, TitleCasePipe } from '@angular/common';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, forkJoin, of } from 'rxjs';
import { DashboardApiService, Wallet } from '../dashboard/dashboard-api.service';
import { MoneyOperationService, MoneyPayload, OperationType, Outcome, PendingOperation } from './money-operation.service';
import { OperationConfirmationComponent } from './operation-confirmation.component';
import { OperationResultComponent } from './operation-result.component';
import { SessionStore } from '../../core/auth/session-store.service';
@Component({selector:'app-operation-page',standalone:true,imports:[NgIf,TitleCasePipe,ReactiveFormsModule,RouterLink,OperationConfirmationComponent,OperationResultComponent],templateUrl:'./operation-page.component.html'})
export class OperationPageComponent implements OnInit {
 private route=inject(ActivatedRoute);private fb=inject(FormBuilder).nonNullable;private operations=inject(MoneyOperationService);private dashboard=inject(DashboardApiService);private session=inject(SessionStore);
 readonly type=this.route.snapshot.data['operation'] as OperationType;
 readonly pageUserId=this.session.userId();
 form=this.fb.group({amount:['',[Validators.required,Validators.pattern(/^(?:0|[1-9][0-9]{0,6})(?:\.[0-9]{1,2})?$/)]],recipientEmail:[''],description:['',[Validators.maxLength(250)]]});
 wallet:Wallet|null=null;pendingRecord:PendingOperation|null=null;payload:MoneyPayload|null=null;outcome:Outcome|null=null;loading=true;pending=false;verified=false;message='';refreshError=false;
 ngOnInit():void {if(this.type==='transfer')this.form.controls.recipientEmail.setValidators([Validators.required,Validators.email,Validators.maxLength(256)]);this.form.controls.recipientEmail.updateValueAndValidity();this.dashboard.wallet().subscribe({next:w=>this.wallet=w,error:()=>{this.message='Unable to load your wallet. Please try again later.';}});this.loadPending();}
 loadPending():void {this.loading=true;this.verified=false;this.message='';if(!this.pageUserId){this.loading=false;this.message='Unable to verify the signed-in account. Please sign in again.';return;}this.operations.restore(this.type,this.pageUserId).subscribe({next:p=>{this.loading=false;this.verified=true;this.pendingRecord=p;if(p)this.outcome={kind:'unknown',message:'A previous operation has an unconfirmed result.'};},error:()=>{this.loading=false;this.message='Unable to verify the signed-in account or pending operation. Please try again.';}});}
 review():void {if(!this.verified)return;this.form.markAllAsTouched();this.message='';const v=this.form.getRawValue();const amount=Number(v.amount);if(this.form.controls.amount.invalid||!Number.isFinite(amount)||amount<=0||amount>1000000){this.message='Enter a valid amount greater than zero, up to 1,000,000 and two decimal places.';return;}if(this.form.controls.recipientEmail.invalid){this.message='Enter a valid recipient email.';return;}if(this.form.controls.description.invalid){this.message='Description cannot exceed 250 characters.';return;}if(!this.wallet){this.message='Wallet information is unavailable. Please return to the dashboard and try again.';return;}this.payload={amount,description:v.description.trim()||null,...(this.type==='transfer'?{recipientEmail:v.recipientEmail.trim()}: {})};}
 submit():void{if(!this.payload||!this.pageUserId||this.pending||this.pendingRecord)return;this.pending=true;this.operations.start(this.type,this.payload,this.pageUserId).subscribe({next:o=>this.handle(o),error:()=>{this.pending=false;this.loadPending();this.message='Unable to start or verify this operation. Please check the pending status.';}});}
 retry():void {if(!this.pendingRecord||this.pending)return;this.pending=true;this.operations.retry(this.pendingRecord).subscribe({next:o=>this.handle(o),error:()=>{this.pending=false;this.message='Unable to verify the account or retry. The operation remains pending.';}});}
 handle(o:Outcome):void {this.pending=false;this.outcome=o;if(o.kind==='unknown'){this.loadPending();return;}this.pendingRecord=null;if(o.kind==='completed'){this.refreshError=false;forkJoin({wallet:this.dashboard.wallet().pipe(catchError(()=>of(null))),history:this.dashboard.recent().pipe(catchError(()=>of(null)))}).subscribe(result=>{this.refreshError=!result.wallet || !result.history;});}}
 edit():void {this.payload=null;this.outcome=null;}
}
