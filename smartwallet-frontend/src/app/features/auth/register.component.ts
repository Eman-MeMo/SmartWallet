import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators, AbstractControl, ValidationErrors } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { AuthApiService } from './auth-api.service';
import { ApiErrorService } from '../../core/api/api-error.service';
const notBlank = (control: AbstractControl): ValidationErrors | null => typeof control.value === 'string' && control.value.trim() ? null : {required: true};
@Component({selector:'app-register', standalone:true, imports:[ReactiveFormsModule, RouterLink], templateUrl:'./register.component.html', styleUrl:'./auth.scss'})
export class RegisterComponent {
  private fb = inject(FormBuilder).nonNullable;
  private api = inject(AuthApiService); private errors = inject(ApiErrorService); private router = inject(Router);
  pending = false; errorMessages: string[] = [];
  form = this.fb.group({firstName:['',[notBlank,Validators.maxLength(100)]],lastName:['',[notBlank,Validators.maxLength(100)]],email:['',[Validators.required,Validators.email,Validators.maxLength(254)]],phoneNumber:['',[Validators.required,Validators.pattern(/^[0-9]{11}$/)]],password:['',[Validators.required,Validators.minLength(8)]],confirmPassword:['',Validators.required]});
  submit(): void {
    if (this.pending) return;
    this.errorMessages = []; this.form.markAllAsTouched();
    if (this.form.invalid || this.form.controls.password.value !== this.form.controls.confirmPassword.value) return;
    const value = this.form.getRawValue();
    this.pending = true;
    this.api.register({...value,firstName:value.firstName.trim(),lastName:value.lastName.trim(),email:value.email.trim(),phoneNumber:value.phoneNumber.trim()}).subscribe({
      next: result => {this.pending = false; this.router.navigate(['/verify-email'], {state:{email:value.email.trim(),verificationEmailSent:result.verificationEmailSent}});},
      error: (err: HttpErrorResponse) => {this.pending = false; const e=this.errors.normalize(err); this.errorMessages=e.validationErrors.length ? e.validationErrors : [e.message];}
    });
  }
}
