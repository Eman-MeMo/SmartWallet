import { Component, OnInit, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CsrfService } from './core/auth/csrf.service';
@Component({ selector: 'app-home', standalone: true, imports: [RouterLink], templateUrl: './home.component.html', styleUrl: './home.component.scss' })
export class HomeComponent implements OnInit {
  private readonly csrf = inject(CsrfService);
  state: 'loading' | 'connected' | 'error' = 'loading';
  ngOnInit(): void { this.checkConnection(); }
  checkConnection(): void {
    this.state = 'loading';
    this.csrf.clear();
    this.csrf.getToken().subscribe({ next: () => this.state = 'connected', error: () => this.state = 'error' });
  }
}
