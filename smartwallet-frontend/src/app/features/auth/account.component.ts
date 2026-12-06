import { Component, inject } from '@angular/core';
import { NgIf } from '@angular/common';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { SessionService } from '../../core/auth/session.service';
import { ApiErrorService } from '../../core/api/api-error.service';

@Component({selector:'app-account',standalone:true,imports:[NgIf,ReactiveFormsModule,RouterLink],templateUrl:'./account.component.html',styleUrl:'./account.component.scss'})
export class AccountComponent {
 private session=inject(SessionService); private router=inject(Router); private errors=inject(ApiErrorService); private fb=inject(FormBuilder).nonNullable;
 readonly form=this.fb.group({currentPassword:['',Validators.required],newPassword:['',[Validators.required,Validators.minLength(8)]],confirmPassword:['',Validators.required]});
 visibility={currentPassword:false,newPassword:false,confirmPassword:false};
 pending=false; signingOut=false; error=''; logoutError=''; uncertain=false;
 changePassword():void {
  if(this.pending || this.signingOut || this.uncertain)return;
  this.error='';this.form.markAllAsTouched();
  const {currentPassword,newPassword,confirmPassword}=this.form.getRawValue();
  if(this.form.invalid || newPassword!==confirmPassword)return;
  this.pending=true;
  this.session.changePassword(currentPassword,newPassword,confirmPassword).subscribe({
   next:()=>{this.pending=false;this.form.reset();this.router.navigate(['/login'],{queryParams:{reason:'password-changed'}});},
   error:(e:unknown)=>{this.pending=false;this.form.reset();
    if(!(e instanceof HttpErrorResponse) || e.status===0 || e.status>=500 || e.status===408){this.uncertain=true;return;}
    if(e.status===400){this.error=typeof e.error?.message==='string' ? e.error.message : 'The request could not be completed. Please try again.';return;}
    if(e.status===401){this.error='Your session has expired. Please sign in again.';return;}
    this.error=this.errors.normalize(e).message;
   }
  });
 }
 logout():void {if(this.signingOut || this.pending)return;this.signingOut=true;this.logoutError='';this.session.logout().subscribe({next:()=>{this.signingOut=false;this.form.reset();this.router.navigate(['/login']);},error:(e:unknown)=>{this.signingOut=false;this.logoutError=e instanceof HttpErrorResponse?this.errors.normalize(e).message:'Unable to sign out. Please try again.';}});}
}
