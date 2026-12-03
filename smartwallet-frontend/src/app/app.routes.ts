import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';
import { LoginComponent } from './features/auth/login.component';
import { AccountComponent } from './features/auth/account.component';
import { DashboardComponent } from './features/dashboard/dashboard.component';
import { HomeComponent } from './home.component';
import { RegisterComponent } from './features/auth/register.component';
import { VerifyComponent } from './features/auth/verify.component';
export const routes: Routes = [
  { path: '', component: HomeComponent, pathMatch: 'full' },
  { path: 'login', component: LoginComponent },
  { path: 'dashboard', component: DashboardComponent, canActivate: [authGuard] },
  { path: 'account', component: AccountComponent, canActivate: [authGuard] },
  { path: 'register', component: RegisterComponent },
  { path: 'verify-email', component: VerifyComponent }
];
