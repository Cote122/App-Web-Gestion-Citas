import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { UserRole } from '../models/models';

export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return auth.isAuthenticated() ? true : router.createUrlTree(['/login']);
};

// HU-45: con la sesión ya abierta (en esta u otra pestaña), el login y el registro llevan al inicio.
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return auth.isAuthenticated() ? router.createUrlTree(['/app/home']) : true;
};

export function roleGuard(...roles: UserRole[]): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    const router = inject(Router);
    const role = auth.user()?.role;
    return role && roles.includes(role) ? true : router.createUrlTree(['/app/home']);
  };
}

export const patientGuard = roleGuard('Paciente');
export const adminGuard = roleGuard('Administrador');
export const professionalGuard = roleGuard('Profesional');
export const cashierGuard = roleGuard('Caja');
