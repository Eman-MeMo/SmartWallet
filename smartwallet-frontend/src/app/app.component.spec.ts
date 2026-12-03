import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { HomeComponent } from './home.component';
import { provideRouter } from '@angular/router';
import { apiInterceptor } from './core/interceptors/api.interceptor';

describe('Foundation connection status', () => {
  it('shows an error and lets the user retry after a backend failure', () => {
    TestBed.configureTestingModule({ imports: [HomeComponent], providers: [provideHttpClient(withInterceptors([apiInterceptor])), provideHttpClientTesting(), provideRouter([])] });
    const fixture = TestBed.createComponent(HomeComponent); const http = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
    http.expectOne('/api/auth/csrf').flush('Proxy error', { status: 500, statusText: 'Proxy Error' }); fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Unable to connect');
    fixture.nativeElement.querySelector('button').click(); fixture.detectChanges();
    http.expectOne('/api/auth/csrf').flush({ token: 'fresh' }); fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Connected to SmartWallet'); http.verify();
  });
});
