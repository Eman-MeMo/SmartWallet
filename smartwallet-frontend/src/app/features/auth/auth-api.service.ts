import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { API_BASE } from '../../core/api/api.config';
export interface RegisterRequest { firstName: string; lastName: string; email: string; phoneNumber: string; password: string; confirmPassword: string; }
export interface RegisterResponse { userId: string; verificationEmailSent: boolean; }
interface MessageResponse { message: string; }
@Injectable({providedIn: 'root'})
export class AuthApiService {
  private readonly http = inject(HttpClient);
  register(request: RegisterRequest) { return this.http.post<RegisterResponse>(`${API_BASE}/auth/register`, request); }
  verifyEmail(email: string, code: string) { return this.http.post<MessageResponse>(`${API_BASE}/auth/verify-email`, {email, code}); }
  resendVerification(email: string) { return this.http.post<MessageResponse>(`${API_BASE}/auth/resend-email-verification`, {email}); }
}
