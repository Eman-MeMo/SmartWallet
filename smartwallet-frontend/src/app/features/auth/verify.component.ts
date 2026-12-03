import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { AuthApiService } from './auth-api.service';
import { ApiErrorService } from '../../core/api/api-error.service';
@Component({selector:'app-verify',standalone:true,imports:[ReactiveFormsModule,RouterLink],templateUrl:'./verify.component.html',styleUrl:'./auth.scss'})
export class VerifyComponent {
 private fb=inject(FormBuilder).nonNullable; private api=inject(AuthApiService); private errors=inject(ApiErrorService); private router=inject(Router);
 private state = this.router.getCurrentNavigation()?.extras.state ?? history.state;
 form=this.fb.group({email:[typeof this.state?.email === 'string' ? this.state.email : '',[Validators.required,Validators.email]],code:['',[Validators.required,Validators.pattern(/^[0-9]{6}$/)]]});
 pending=false; sending=false; verified=false; error=''; notice= this.state?.verificationEmailSent === false ? 'Your account was created, but we could not send the verification email. Please try resending it.' : '';
 verify():void { if(this.pending || this.sending)return; this.form.markAllAsTouched(); this.error=''; if(this.form.invalid)return; this.pending=true; const {email,code}=this.form.getRawValue(); this.api.verifyEmail(email.trim(),code).subscribe({next:()=>{this.pending=false;this.verified=true;this.notice='';},error:(e:HttpErrorResponse)=>{this.pending=false;this.error=this.errors.normalize(e).message;}}); }
 resend():void { if(this.pending || this.sending)return; const email=this.form.controls.email; email.markAsTouched(); this.error=''; this.notice=''; if(email.invalid)return; this.sending=true;this.api.resendVerification(email.value.trim()).subscribe({next:res=>{this.sending=false;this.notice=res.message;},error:(e:HttpErrorResponse)=>{this.sending=false;this.error=this.errors.normalize(e).message;}}); }
}
