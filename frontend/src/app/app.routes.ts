import { Routes } from '@angular/router';
import { adminGuard, authGuard, cashierGuard, guestGuard, patientGuard, professionalGuard } from './core/auth.guard';
import { LoginComponent } from './pages/login/login.component';
import { RegisterComponent } from './pages/register/register.component';
import { ShellComponent } from './layout/shell/shell.component';
import { HomeComponent } from './pages/home/home.component';
import { BookingComponent } from './pages/booking/booking.component';
import { AppointmentsComponent } from './pages/appointments/appointments.component';
import { ForgotPasswordComponent } from './pages/password/forgot-password.component';
import { ResetPasswordComponent } from './pages/password/reset-password.component';
import { AdminSpecialtiesComponent } from './pages/admin/specialties/admin-specialties.component';
import { AdminProfessionalsComponent } from './pages/admin/professionals/admin-professionals.component';
import { AdminPatientsComponent } from './pages/admin/patients/admin-patients.component';
import { AdminSchedulesComponent } from './pages/admin/schedules/admin-schedules.component';
import { AdminUsersComponent } from './pages/admin/users/admin-users.component';
import { AdminAuditComponent } from './pages/admin/audit/admin-audit.component';
import { AdminStatisticsComponent } from './pages/admin/statistics/admin-statistics.component';
import { AgendaComponent } from './pages/agenda/agenda.component';
import { ProfessionalAbsencesComponent } from './pages/professional/absences/professional-absences.component';
import { ResultsComponent } from './pages/results/results.component';
import { PrescriptionsComponent } from './pages/prescriptions/prescriptions.component';
import { AdminPrescriptionsComponent } from './pages/admin/prescriptions/admin-prescriptions.component';
import { ProfileComponent } from './pages/profile/profile.component';
import { AdminAppointmentRequestsComponent } from './pages/admin/appointment-requests/appointment-requests.component';
import { ProfessionalChangeRequestsComponent } from './pages/professional/change-requests/change-requests.component';
import { MedicalAttentionComponent } from './pages/agenda/medical-attention.component';
import { CashierPaymentsComponent } from './pages/cashier/payments/cashier-payments.component';
import { PayPalReturnComponent } from './pages/payments/paypal-return.component';
import { PaymentReportsComponent } from './pages/admin/payment-reports/payment-reports.component';
import { AdminAppointmentFeedbackComponent } from './pages/admin/appointment-feedback/appointment-feedback.component';
import { ProfessionalReportsComponent } from './pages/professional/professional-reports/professional-reports.component';

export const routes: Routes = [
  { path: 'login', component: LoginComponent, canActivate: [guestGuard] },
  { path: 'register', component: RegisterComponent, canActivate: [guestGuard] },
  {
    path: 'app',
    component: ShellComponent,
    canActivate: [authGuard],
    children: [
      { path: 'home', component: HomeComponent },
      { path: 'profile', component: ProfileComponent },
      { path: 'book', component: BookingComponent, canActivate: [patientGuard] },
      { path: 'appointments', component: AppointmentsComponent, canActivate: [patientGuard] },
      { path: 'payments/paypal-return', component: PayPalReturnComponent, canActivate: [patientGuard] },
      { path: 'results', component: ResultsComponent, canActivate: [patientGuard] },
      { path: 'prescriptions', component: PrescriptionsComponent, canActivate: [patientGuard] },
      { path: 'prescriptions/appointments/:appointmentId', component: PrescriptionsComponent, canActivate: [professionalGuard] },
      { path: 'results/appointments/:appointmentId', component: ResultsComponent, canActivate: [professionalGuard] },
      { path: 'admin/users', component: AdminUsersComponent, canActivate: [adminGuard] },
      // HU-29 y HU-30: estadísticas de citas (solo Administrador).
      { path: 'admin/statistics', component: AdminStatisticsComponent, canActivate: [adminGuard] },
      { path: 'admin/prescriptions', component: AdminPrescriptionsComponent, canActivate: [adminGuard] },
      { path: 'admin/specialties', component: AdminSpecialtiesComponent, canActivate: [adminGuard] },
      { path: 'admin/professionals', component: AdminProfessionalsComponent, canActivate: [adminGuard] },
      // HU-31: lista y exportación de pacientes (solo Administrador).
      { path: 'admin/patients', component: AdminPatientsComponent, canActivate: [adminGuard] },
      { path: 'admin/schedules', component: AdminSchedulesComponent, canActivate: [adminGuard] },
      { path: 'admin/audit', component: AdminAuditComponent, canActivate: [adminGuard] },
      { path: 'admin/payment-reports', component: PaymentReportsComponent, canActivate: [adminGuard] },
      { path: 'admin/appointment-feedback', component: AdminAppointmentFeedbackComponent, canActivate: [adminGuard] },
      { path: 'agenda', component: AgendaComponent, canActivate: [professionalGuard] },
      { path: 'agenda/atencion/:appointmentId', component: MedicalAttentionComponent, canActivate: [professionalGuard] },
      { path: 'professional/absences', component: ProfessionalAbsencesComponent, canActivate: [professionalGuard] },
      { path: 'cashier/payments', component: CashierPaymentsComponent, canActivate: [cashierGuard] },
      { path: '', pathMatch: 'full', redirectTo: 'home' },
      { path: 'admin/appointment-requests', component: AdminAppointmentRequestsComponent, canActivate: [adminGuard] },
      { path: 'professional/change-requests', component: ProfessionalChangeRequestsComponent, canActivate: [professionalGuard] },
      { path: 'professional/reports/attentions', component: ProfessionalReportsComponent, canActivate: [professionalGuard] }
    ]
  },
  // HU-04: recuperación de contraseña por correo.
  { path: 'forgot-password', component: ForgotPasswordComponent },
  { path: 'reset-password', component: ResetPasswordComponent },
  { path: '', pathMatch: 'full', redirectTo: 'login' },
  { path: '**', redirectTo: 'login' }
];

