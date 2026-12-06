import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { HomeComponent } from './home.component';
describe('Welcome page', () => {
  it('offers direct sign in and registration links', () => {
    TestBed.configureTestingModule({ imports: [HomeComponent], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(HomeComponent); fixture.detectChanges();
    const links = Array.from(fixture.nativeElement.querySelectorAll('a')) as HTMLAnchorElement[];
    expect(links.some(link => link.getAttribute('href') === '/login')).toBeTrue();
    expect(links.some(link => link.getAttribute('href') === '/register')).toBeTrue();
    expect(fixture.nativeElement.textContent).not.toContain('Connected to SmartWallet');
  });
});
