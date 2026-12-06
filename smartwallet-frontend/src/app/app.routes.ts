import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';
import { LoginComponent } from './features/auth/login.component';
import { AccountComponent } from './features/auth/account.component';
import { DashboardComponent } from './features/dashboard/dashboard.component';
import { OperationPageComponent } from './features/wallet/operation-page.component';
import { HistoryComponent } from './features/transactions/history.component';
import { DetailsComponent } from './features/transactions/details.component';
import { HomeComponent } from './home.component';
import { RegisterComponent } from './features/auth/register.component';
import { VerifyComponent } from './features/auth/verify.component';
export const routes: Routes = [
  { path: '', component: HomeComponent, pathMatch: 'full' },
  { path: 'login', component: LoginComponent },
  { path: 'dashboard', component: DashboardComponent, canActivate: [authGuard] },
  { path: 'wallet/deposit', component: OperationPageComponent, canActivate: [authGuard], data: { operation: 'deposit' } },
  { path: 'wallet/withdraw', component: OperationPageComponent, canActivate: [authGuard], data: { operation: 'withdraw' } },
  { path: 'wallet/transfer', component: OperationPageComponent, canActivate: [authGuard], data: { operation: 'transfer' } },
  { path: 'transactions', component: HistoryComponent, canActivate: [authGuard] },
  { path: 'transactions/:referenceNumber', component: DetailsComponent, canActivate: [authGuard] },
  { path: 'account', component: AccountComponent, canActivate: [authGuard] },
  { path: 'register', component: RegisterComponent },
  { path: 'verify-email', component: VerifyComponent }
];
