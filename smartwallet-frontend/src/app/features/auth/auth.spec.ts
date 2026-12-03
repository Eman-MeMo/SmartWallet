import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter, Router } from '@angular/router';
import { RegisterComponent } from './register.component';
import { VerifyComponent } from './verify.component';

describe('Registration and email verification', () => {
  let http: HttpTestingController;
  beforeEach(() => { TestBed.configureTestingModule({imports:[RegisterComponent,VerifyComponent],providers:[provideHttpClient(),provideHttpClientTesting(),provideRouter([])]}); http=TestBed.inject(HttpTestingController); });
  afterEach(() => http.verify());
  it('blocks invalid registration and password mismatch', () => {
    const c=TestBed.createComponent(RegisterComponent).componentInstance; c.submit(); http.expectNone('/api/auth/register');
    c.form.setValue({firstName:'Eman',lastName:'Test',email:'test@example.com',phoneNumber:'01012345678',password:'Password1!',confirmPassword:'different'}); c.submit(); http.expectNone('/api/auth/register'); expect(c.form.controls.confirmPassword.touched).toBeTrue();
  });
  it('sends registration contract and carries delivery status to verification', () => {
    const c=TestBed.createComponent(RegisterComponent).componentInstance; const router=TestBed.inject(Router); const navigate=spyOn(router,'navigate').and.resolveTo(true);
    c.form.setValue({firstName:' Eman ',lastName:'Test',email:'test@example.com',phoneNumber:'01012345678',password:'Password1!',confirmPassword:'Password1!'}); c.submit();
    const req=http.expectOne('/api/auth/register'); expect(req.request.body.firstName).toBe('Eman'); expect(req.request.body.confirmPassword).toBe('Password1!'); req.flush({userId:'1',verificationEmailSent:false},{status:201,statusText:'Created'});
    expect(navigate).toHaveBeenCalledWith(['/verify-email'],{state:{email:'test@example.com',verificationEmailSent:false}});
  });
  it('shows backend registration errors', () => {
    const c=TestBed.createComponent(RegisterComponent).componentInstance; c.form.setValue({firstName:'Eman',lastName:'Test',email:'test@example.com',phoneNumber:'01012345678',password:'Password1!',confirmPassword:'Password1!'}); c.submit(); http.expectOne('/api/auth/register').flush({errors:['Email is already registered.']},{status:400,statusText:'Bad Request'}); expect(c.errorMessages).toEqual(['Email is already registered.']); expect(c.pending).toBeFalse();
  });
  it('validates and submits verification code, then shows success', () => {
    const c=TestBed.createComponent(VerifyComponent).componentInstance; c.form.setValue({email:'test@example.com',code:'12'}); c.verify(); http.expectNone('/api/auth/verify-email');
    c.form.controls.code.setValue('123456'); c.verify(); const req=http.expectOne('/api/auth/verify-email'); expect(req.request.body).toEqual({email:'test@example.com',code:'123456'}); req.flush({message:'Email confirmed.'}); expect(c.verified).toBeTrue();
  });
  it('shows invalid code and generic resend response', () => {
    const c=TestBed.createComponent(VerifyComponent).componentInstance; c.form.setValue({email:'test@example.com',code:'123456'}); c.verify(); http.expectOne('/api/auth/verify-email').flush({message:'Invalid or expired verification code.'},{status:400,statusText:'Bad Request'}); expect(c.error).toContain('Invalid or expired');
    c.resend(); const req=http.expectOne('/api/auth/resend-email-verification'); expect(req.request.body).toEqual({email:'test@example.com'}); req.flush({message:'If the account is eligible, a verification email will be sent.'}); expect(c.notice).toContain('If the account is eligible');
  });
});
