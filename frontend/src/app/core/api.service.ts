import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { AbsenceType, AdminPaymentReport, AdminProfessional, AdminSpecialty, AdminUser, AffectedAppointment, Appointment, AvailabilitySlot, CashierDailySummary, CashierPayment, CreateAbsenceResponse, MedicalRecord, PayPalCheckoutConfiguration, PayPalLink, PayPalOrder, PaymentChannel, PaymentSummary, Professional, ProfessionalAbsence, ProfessionalAgendaItem, ProfessionalAppointmentDetail, ProfessionalSchedule, RoleDefinition, Specialty, UserRole, WaitlistItem, WaitlistResponse, WeeklyScheduleEntry } from '../models/models';
import { Observable } from 'rxjs';
import { MedicalDocument, MedicalDocumentLimits } from '../models/models';
import { ClinicalResult, ClinicalResultFile, SaveClinicalResult } from '../models/models';
import { Prescription, PrescriptionItem, PatientIndication } from '../models/models';
import { AdminPrescription, CorrectPrescription, PrescriptionCorrection } from '../models/models';
import { AdminAppointmentChangeRequest } from '../models/models';
import { AppointmentChangeRequest } from '../models/models';
import { PatientAppointmentFeedback, CreateAppointmentFeedbackRequest } from '../models/models';
import { AdminAppointmentFeedbackFilters, AdminAppointmentFeedbackPage, AdminAppointmentFeedbackSummary } from '../models/models';
import { ProfessionalAttentionReportResponse } from '../models/models';
import { PatientFollowUpPlan, ProfessionalFollowUpPlan, SaveFollowUpPlanRequest } from '../models/models';
@Injectable({ providedIn: 'root' })
export class ApiService {
  constructor(private readonly http: HttpClient) {}
  adminPrescriptions(patientDni: string) { return this.http.get<AdminPrescription[]>('/api/admin/prescriptions', { params: { patientDni } }); }
  adminPrescription(id: string) { return this.http.get<AdminPrescription>(`/api/admin/prescriptions/${id}`); }
  prescriptionCorrections(id: string) { return this.http.get<PrescriptionCorrection[]>(`/api/admin/prescriptions/${id}/corrections`); }
  correctPrescription(id: string, request: CorrectPrescription) { return this.http.put<AdminPrescription>(`/api/admin/prescriptions/${id}`, request); }
  myPrescriptions() { return this.http.get<Prescription[]>('/api/prescriptions/mine'); }
  myIndications() { return this.http.get<PatientIndication[]>('/api/prescriptions/indications/mine'); }
  prescription(id: string) { return this.http.get<Prescription>(`/api/prescriptions/${id}`); }
  indication(id: string) { return this.http.get<PatientIndication>(`/api/prescriptions/indications/${id}`); }
  appointmentPrescriptions(id: string) { return this.http.get<Prescription[]>(`/api/prescriptions/appointments/${id}`); }
  issuePrescription(id: string, payload: { generalIndications: string | null; items: PrescriptionItem[] }) { return this.http.post<Prescription>(`/api/prescriptions/appointments/${id}`, payload); }
  deactivatePrescription(id: string) { return this.http.delete<Prescription>(`/api/prescriptions/${id}`); }

  myClinicalResults() { return this.http.get<ClinicalResult[]>('/api/clinical-results/mine'); }
  appointmentResults(id: string) { return this.http.get<ClinicalResult[]>(`/api/clinical-results/appointments/${id}`); }
  clinicalResult(id: string) { return this.http.get<ClinicalResult>(`/api/clinical-results/${id}`); }
  createClinicalResult(id: string, payload: SaveClinicalResult) {
    return this.http.post<ClinicalResult>(`/api/clinical-results/appointments/${id}`, payload);
  }
  updateClinicalResult(id: string, payload: SaveClinicalResult) {
    return this.http.put<ClinicalResult>(`/api/clinical-results/${id}`, payload);
  }
  publishClinicalResult(id: string, publish: boolean) {
    return this.http.patch<ClinicalResult>(`/api/clinical-results/${id}/publication`, { publish });
  }
  uploadClinicalResultFile(id: string, file: File) {
    const payload = new FormData(); payload.append('file', file);
    return this.http.post<ClinicalResultFile>(`/api/clinical-results/${id}/files`, payload);
  }
  downloadClinicalResultFile(id: string, fileId: string) {
    return this.http.get(`/api/clinical-results/${id}/files/${fileId}/download`, { responseType: 'blob' });
  }

  medicalDocumentLimits() {
    return this.http.get<MedicalDocumentLimits>('/api/medical-documents/limits');
  }

  medicalDocuments(appointmentId: string) {
    return this.http.get<MedicalDocument[]>(`/api/medical-documents/appointments/${appointmentId}`);
  }

  uploadMedicalDocument(appointmentId: string, file: File, isVisibleToPatient?: boolean) {
    const payload = new FormData();
    payload.append('file', file);
    if (isVisibleToPatient !== undefined) payload.append('isVisibleToPatient', String(isVisibleToPatient));
    return this.http.post<MedicalDocument>(`/api/medical-documents/appointments/${appointmentId}`, payload);
  }

  downloadMedicalDocument(id: string) {
    return this.http.get(`/api/medical-documents/${id}/download`, { responseType: 'blob' });
  }

  updateMedicalDocumentVisibility(id: string, isVisibleToPatient: boolean) {
    return this.http.patch<MedicalDocument>(`/api/medical-documents/${id}/visibility`, { isVisibleToPatient });
  }

  specialties() {
    return this.http.get<Specialty[]>('/api/specialties');
  }

  professionals(specialtyId: string) {
    return this.http.get<Professional[]>('/api/professionals', { params: { specialtyId } });
  }

  availability(professionalId: string) {
    const from = new Date().toISOString();
    const to = new Date(Date.now() + 30 * 24 * 60 * 60 * 1000).toISOString();
    return this.http.get<AvailabilitySlot[]>('/api/availability', { params: { professionalId, from, to } });
  }

  myAppointments() {
    return this.http.get<Appointment[]>('/api/appointments/mine');
  }

  createAppointment(slotId: string) {
    return this.http.post<Appointment>('/api/appointments', { slotId });
  }

  cancelAppointment(id: string) {
    return this.http.delete<void>(`/api/appointments/${id}`);
  }

  rescheduleAppointment(id: string, slotId: string) {
    return this.http.put<Appointment>(`/api/appointments/${id}/reschedule`, { slotId });
  }

  respondAttendance(id: string, response: 'Confirmada' | 'NoAsistira') {
    return this.http.put<Appointment>(`/api/appointments/${id}/attendance`, { response });
  }

  appointmentPayment(appointmentId: string) {
    return this.http.get<PaymentSummary>(`/api/payments/appointments/${appointmentId}`);
  }

  createPatientPayPalLink(appointmentId: string) {
    return this.http.post<PayPalLink>(`/api/payments/appointments/${appointmentId}/paypal-link`, {});
  }

  paypalCheckoutConfiguration() {
    return this.http.get<PayPalCheckoutConfiguration>('/api/payments/paypal-checkout-configuration');
  }

  createPatientPayPalOrder(appointmentId: string, channel: Extract<PaymentChannel, 'PayPal' | 'Tarjeta'>) {
    return this.http.post<PayPalOrder>(`/api/payments/appointments/${appointmentId}/paypal-order`, { channel });
  }

  capturePayPal(orderId: string) {
    return this.http.post<PaymentSummary>(`/api/payments/paypal/${encodeURIComponent(orderId)}/capture`, {});
  }

  cancelPayPal(orderId: string) {
    return this.http.post<PaymentSummary>(`/api/payments/paypal/${encodeURIComponent(orderId)}/cancel`, {});
  }

  cashierPayments(search = '', status = '') {
    return this.http.get<CashierPayment[]>('/api/cashier/payments', { params: { search, status } });
  }

  cashierDailySummary() {
    return this.http.get<CashierDailySummary>('/api/cashier/payments/daily-summary');
  }

  cashierCreatePayPalLink(paymentId: string) {
    return this.http.post<PayPalLink>(`/api/cashier/payments/${paymentId}/paypal-link`, {});
  }

  cashierVerifyPayPal(paymentId: string) {
    return this.http.post<CashierPayment>(`/api/cashier/payments/${paymentId}/verify`, {});
  }

  cashierRegisterCash(paymentId: string, notes: string | null) {
    return this.http.post<CashierPayment>(`/api/cashier/payments/${paymentId}/cash`, { notes });
  }

  cashierResendPaymentReceipt(paymentId: string, email: string) {
    return this.http.post<{ message: string; email: string; type: 'Payment' | 'Refund' }>(
      `/api/cashier/payments/${paymentId}/receipt-email`, { email });
  }

  cashierRefundPayment(paymentId: string, reason: string) {
    return this.http.post<CashierPayment>(`/api/cashier/payments/${paymentId}/refund`, { reason });
  }


  adminPaymentReport(from: string, to: string) {
    return this.http.get<AdminPaymentReport>('/api/admin/payment-reports', { params: { from, to } });
  }

  joinWaitlist(slotId: string) {
    return this.http.post<WaitlistResponse>('/api/waitlist', { slotId });
  }

  myWaitlist() {
    return this.http.get<WaitlistItem[]>('/api/waitlist/mine');
  }

  cancelWaitlist(id: string) {
    return this.http.delete<{ message: string }>(`/api/waitlist/${id}`);
  }

  adminSpecialties() {
    return this.http.get<AdminSpecialty[]>('/api/admin/specialties');
  }

  professionalSchedule(id: string) {
    return this.http.get<ProfessionalSchedule>(`/api/admin/professionals/${id}/schedule`);
  }

  saveProfessionalSchedule(id: string, slots: WeeklyScheduleEntry[]) {
    return this.http.put<ProfessionalSchedule>(`/api/admin/professionals/${id}/schedule`, { slots });
  }

  createSpecialty(payload: { name: string; description: string; price: number }) {
    return this.http.post<AdminSpecialty>('/api/admin/specialties', payload);
  }

  updateSpecialty(id: string, payload: { name: string; description: string; price: number }) {
    return this.http.put<AdminSpecialty>(`/api/admin/specialties/${id}`, payload);
  }

  setSpecialtyActive(id: string, isActive: boolean) {
    return this.http.patch<AdminSpecialty>(`/api/admin/specialties/${id}/status`, { isActive });
  }

  adminProfessionals() {
    return this.http.get<AdminProfessional[]>('/api/admin/professionals');
  }

  // HU-44: registra al profesional junto con su cuenta (rol Profesional).
  createProfessional(payload: { dni: string; email: string; password: string; fullName: string; office: string; specialtyId: string }) {
    return this.http.post<AdminProfessional>('/api/admin/professionals', payload);
  }

  updateProfessional(id: string, payload: { fullName: string; office: string; specialtyId: string }) {
    return this.http.put<AdminProfessional>(`/api/admin/professionals/${id}`, payload);
  }

  setProfessionalActive(id: string, isActive: boolean) {
    return this.http.patch<AdminProfessional>(`/api/admin/professionals/${id}/status`, { isActive });
  }

  adminUsers() {
    return this.http.get<AdminUser[]>('/api/admin/users');
  }

  roleDefinitions() {
    return this.http.get<RoleDefinition[]>('/api/admin/users/roles');
  }

    updateUserRole(id: string, role: UserRole) {
    return this.http.patch<AdminUser>(`/api/admin/users/${id}/role`, { role });
  }

  professionalAgenda(date?: string) {
    return this.http.get<ProfessionalAgendaItem[]>('/api/professional/agenda', { params: { date: date || '' } });
  }

  professionalAppointmentDetail(id: string) {
    return this.http.get<ProfessionalAppointmentDetail>(`/api/professional/agenda/${id}`);
  }

  getMedicalRecordByAppointment(appointmentId: string): Observable<MedicalRecord> {
    return this.http.get<MedicalRecord>(`/api/medicalrecords/appointment/${appointmentId}`);
  }

  createMedicalRecord(payload: any): Observable<any> {
    return this.http.post('/api/medicalrecords', payload);
  }

  getProfessionalAvailableSlots() {
    return this.http.get<any[]>('/api/professional/agenda/available-slots');
  }

  cancelProfessionalAppointment(appointmentId: string, reason?: string) {
    return this.http.patch<any>(`/api/professional/agenda/${appointmentId}/cancel`, { reason });
  }

  rescheduleProfessionalAppointment(appointmentId: string, slotId: string, reason?: string) {
    return this.http.patch<any>(`/api/professional/agenda/${appointmentId}/reschedule`, { slotId, reason });
  }
  // HU-14: ausencias del profesional
  myAbsences() {
    return this.http.get<ProfessionalAbsence[]>('/api/professional/absences');
  }

  createAbsence(payload: { type: AbsenceType; startDate: string; endDate: string; reason: string }) {
    return this.http.post<CreateAbsenceResponse>('/api/professional/absences', payload);
  }

  absenceAffected(id: string) {
    return this.http.get<AffectedAppointment[]>(`/api/professional/absences/${id}/affected`);
  }

  cancelAbsence(id: string) {
    return this.http.delete<ProfessionalAbsence>(`/api/professional/absences/${id}`);
  }

  // HU-47: revisión administrativa de solicitudes de cambios de citas.
  adminPendingAppointmentChangeRequests() {
    return this.http.get<AdminAppointmentChangeRequest[]>(
      '/api/admin/appointment-requests/pending'
    );
  }

  approveAppointmentChangeRequest(id: string, adminComment: string | null) {
    return this.http.patch<void>(
      `/api/admin/appointment-requests/${id}/approve`,
      { adminComment }
    );
  }

  rejectAppointmentChangeRequest(id: string, adminComment: string | null) {
    return this.http.patch<void>(
      `/api/admin/appointment-requests/${id}/reject`,
      { adminComment }
    );
  }

  professionalChangeRequests() {
    return this.http.get<AppointmentChangeRequest[]>(
      '/api/professional/agenda/change-requests'
    );
  }

  professionalFollowUpPlan(appointmentId: string) {
    return this.http.get<ProfessionalFollowUpPlan | null>(
      `/api/follow-up-plans/appointment/${appointmentId}`
    );
  }

  saveFollowUpPlan(
    appointmentId: string,
    payload: SaveFollowUpPlanRequest
  ) {
    return this.http.put<ProfessionalFollowUpPlan>(
      `/api/follow-up-plans/appointment/${appointmentId}`,
      payload
    );
  }

  myFollowUpPlans() {
    return this.http.get<PatientFollowUpPlan[]>(
      '/api/follow-up-plans/mine'
    );
  }

  myAppointmentFeedback() {
    return this.http.get<PatientAppointmentFeedback[]>(
      '/api/appointment-feedback/mine'
    );
  }

  createAppointmentFeedback(
    appointmentId: string,
    payload: CreateAppointmentFeedbackRequest
  ) {
    return this.http.post<PatientAppointmentFeedback>(
      `/api/appointment-feedback/${appointmentId}`,
      payload
    );
  }

  adminAppointmentFeedback(filters: AdminAppointmentFeedbackFilters) {
    const params = this.feedbackParams(filters);

    return this.http.get<AdminAppointmentFeedbackPage>(
      '/api/admin/appointment-feedback',
      { params }
    );
  }

  adminAppointmentFeedbackSummary(filters: AdminAppointmentFeedbackFilters) {
    const params = this.feedbackParams(filters);

    return this.http.get<AdminAppointmentFeedbackSummary>(
      '/api/admin/appointment-feedback/summary',
      { params }
    );
  }

  private feedbackParams(filters: AdminAppointmentFeedbackFilters): HttpParams {
    let params = new HttpParams();

    if (filters.from) params = params.set('from', filters.from);
    if (filters.to) params = params.set('to', filters.to);

    if (filters.rating !== undefined) {
      params = params.set('rating', filters.rating);
    }

    if (filters.professionalId) {
      params = params.set('professionalId', filters.professionalId);
    }

    if (filters.patientId) {
      params = params.set('patientId', filters.patientId);
    }

    if (filters.page !== undefined) {
      params = params.set('page', filters.page);
    }

    if (filters.pageSize !== undefined) {
      params = params.set('pageSize', filters.pageSize);
    }

    return params;
  }

  professionalAttentionReport(startDate: string, endDate: string, page = 1, pageSize = 10) {
    return this.http.get<ProfessionalAttentionReportResponse>(
      '/api/professional/reports/attentions',
      {
        params: {
          startDate,
          endDate,
          page: String(page),
          pageSize: String(pageSize)
        }
      }
    );
  }

  downloadProfessionalAttentionReport(
    startDate: string,
    endDate: string
  ) {
    return this.http.get(
      '/api/professional/reports/attentions/export.xlsx',
      {
        params: { startDate, endDate },
        responseType: 'blob'
      }
    );
  }
}
