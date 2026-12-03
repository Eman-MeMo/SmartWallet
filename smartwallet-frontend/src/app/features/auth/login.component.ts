import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { SessionService } from '../../core/auth/session.service';
import { ApiErrorService } from '../../core/api/api-error.service';
@Component({selector:'app-login',standalone:true,imports:[ReactiveFormsModule,RouterLink],templateUrl:'./login.component.html',styleUrl:'./auth.scss'})
export class LoginComponent {
 private fb=inject(FormBuilder).nonNullable; private session=inject(SessionService); private router=inject(Router); private route=inject(ActivatedRoute); private errors=inject(ApiErrorService);
 form=this.fb.group({email:['',[Validators.required,Validators.email]],password:['',Validators.required]}); pending=false; error='';
 reason=this.route.snapshot.queryParamMap.get('reason');
 submit():void {if(this.pending)return;this.form.markAllAsTouched();this.error='';if(this.form.invalid)return;this.pending=true;const {email,password}=this.form.getRawValue();
  this.session.login(email,password).subscribe({next:()=>{this.pending=false;this.form.controls.password.reset();this.router.navigate(['/dashboard']);},error:(e:unknown)=>{this.pending=false;this.form.controls.password.reset();this.error=e instanceof HttpErrorResponse ? this.errors.normalize(e).message : 'Unable to complete sign in. Please try again.';}});
 }
}
