import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of } from 'rxjs';
import { SessionService } from './session.service';
export const authGuard: CanActivateFn = () => {
 const router=inject(Router);
 return inject(SessionService).check().pipe(map(ok=>ok ? true : router.createUrlTree(['/login'],{queryParams:{reason:'session'}})),
 catchError(()=>of(router.createUrlTree(['/login'],{queryParams:{reason:'unavailable'}}))));
};
