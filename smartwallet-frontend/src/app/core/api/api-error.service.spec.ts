import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { ApiErrorService } from './api-error.service';
describe('API errors', () => {
  const service = new ApiErrorService();
  it('maps validation errors and retry header', () => {
    const result = service.normalize(new HttpErrorResponse({ status: 400, error: { errors: { amount: ['Invalid amount'] } }, headers: new HttpHeaders({ 'Retry-After': '5' }) }));
    expect(result.message).toBe('Invalid amount'); expect(result.retryAfter).toBe('5');
  });
  it('does not expose server error details', () => {
    const result = service.normalize(new HttpErrorResponse({ status: 500, error: { detail: 'secret' } })); expect(result.message).not.toContain('secret');
  });
});
