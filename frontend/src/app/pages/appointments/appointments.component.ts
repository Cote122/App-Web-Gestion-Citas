import { Component, NgZone, OnInit } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { finalize, firstValueFrom, forkJoin } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { Appointment, PatientFollowUpPlan, WaitlistItem } from '../../models/models';
import { AlertModalComponent } from '../../shared/alert-modal/alert-modal.component';
import { ConfirmModalComponent } from '../../shared/confirm-modal/confirm-modal.component';
import { MedicalDocumentsComponent } from '../../shared/medical-documents/medical-documents.component';
import { PatientAppointmentFeedback } from '../../models/models';

@Component({
  selector: 'app-appointments',
  standalone: true,
  imports: [CommonModule, DatePipe, FormsModule, AlertModalComponent, ConfirmModalComponent, MedicalDocumentsComponent],
  templateUrl: './appointments.component.html',
  styleUrl: './appointments.component.css'
})
export class AppointmentsComponent implements OnInit {
  readonly weekdays = ['L', 'M', 'M', 'J', 'V', 'S', 'D'];
  readonly pageSize = 6;
  items: Appointment[] = [];
  waitlist: WaitlistItem[] = [];
  documentsAppointment?: Appointment;

  loading = false;
  fromDate = '';
  toDate = '';
  dateError = '';
  appliedFrom = '';
  appliedTo = '';
  displayedMonth = new Date().toISOString().slice(0, 7);
  expandedDay: string | null = null;
  historyPage = 1;
  upcomingPage = 1;
  waitlistPage = 1;

  alertTitle = '';
  alertMessage = '';

  appointmentToCancel?: Appointment;
  waitlistToCancel?: WaitlistItem;

  attendanceAppointment?: Appointment;
  attendanceResponse?: 'Confirmada' | 'NoAsistira';
  paymentAppointment?: Appointment;
  processingPaymentId = '';
  paymentMode: 'options' | 'card' = 'options';
  paypalLoading = false;
  paypalError = '';
  paypalEligible = false;
  cardEligible = false;
  cardFieldsReady = false;
  cardPostalCode = '';

  private paypalSdk: any;
  private paypalCheckoutSession: any;
  private paypalCardSession: any;
  private activeCardOrderId = '';
  private checkoutVersion = 0;

  constructor(
    private readonly api: ApiService,
    private readonly router: Router,
    private readonly zone: NgZone
  ) {}

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading = true;

    forkJoin({
      appointments: this.api.myAppointments(),
      waitlist: this.api.myWaitlist(),
      feedbacks: this.api.myAppointmentFeedback(),
      followUpPlans: this.api.myFollowUpPlans()
    })
      .pipe(finalize(() => this.loading = false))
      .subscribe({
        next: result => {
          this.items = result.appointments;
          this.waitlist = result.waitlist;
          this.feedbackByAppointment = new Map(
            result.feedbacks.map(feedback => [
              feedback.appointmentId,
              feedback
            ])
          );
          this.followUpByAppointment = new Map(
            result.followUpPlans.map(plan => [plan.appointmentId, plan])
          );
          if (!this.expandedDay && this.appointmentHistory.length) {
            this.displayedMonth = this.localDate(this.appointmentHistory[0].startAt).slice(0, 7);
          }
          this.clampPages();
        },
        error: error => {
          this.showAlert(
            'No se pudo cargar la información',
            error?.error?.message ?? 'No se pudieron consultar tus citas y lista de espera.'
          );
        }
      });
  }

  get upcomingAppointments(): Appointment[] {
    const now = Date.now();

    return this.items
      .filter(item =>
        item.status === 'Confirmada' &&
        new Date(item.startAt).getTime() > now
      )
      .sort((a, b) =>
        new Date(a.startAt).getTime() - new Date(b.startAt).getTime()
      );
  }

  get appointmentHistory(): Appointment[] {
    const upcomingIds = new Set(this.upcomingAppointments.map(x => x.id));

    return this.items
      .filter(item => !upcomingIds.has(item.id))
      .sort((a, b) =>
        new Date(b.startAt).getTime() - new Date(a.startAt).getTime()
      );
  }

  get filteredHistory(): Appointment[] {
    return this.appointmentHistory.filter(item => {
      const day = this.localDate(item.startAt);
      return (!this.appliedFrom || day >= this.appliedFrom) && (!this.appliedTo || day <= this.appliedTo);
    });
  }

  get historyDays(): string[] {
    return [...new Set(this.filteredHistory.map(x => this.localDate(x.startAt)))].sort().reverse();
  }

  get visibleHistoryDays(): string[] {
    return this.historyDays.slice((this.historyPage - 1) * this.pageSize, this.historyPage * this.pageSize);
  }

  get historyPages(): number { return Math.max(1, Math.ceil(this.historyDays.length / this.pageSize)); }
  get upcomingPages(): number { return Math.max(1, Math.ceil(this.upcomingAppointments.length / this.pageSize)); }
  get waitlistPages(): number { return Math.max(1, Math.ceil(this.waitlist.length / this.pageSize)); }
  get visibleUpcoming(): Appointment[] { return this.upcomingAppointments.slice((this.upcomingPage - 1) * this.pageSize, this.upcomingPage * this.pageSize); }
  get visibleWaitlist(): WaitlistItem[] { return this.waitlist.slice((this.waitlistPage - 1) * this.pageSize, this.waitlistPage * this.pageSize); }

  get calendarDays(): Array<{ date: string; count: number } | null> {
    const [year, month] = this.displayedMonth.split('-').map(Number);
    const first = new Date(Date.UTC(year, month - 1, 1));
    const blanks = (first.getUTCDay() + 6) % 7;
    const countByDay = new Map<string, number>();
    for (const item of this.filteredHistory) {
      const date = this.localDate(item.startAt);
      countByDay.set(date, (countByDay.get(date) ?? 0) + 1);
    }
    const days = new Date(Date.UTC(year, month, 0)).getUTCDate();
    return [...Array(blanks).fill(null), ...Array.from({ length: days }, (_, i) => {
      const date = `${year}-${String(month).padStart(2, '0')}-${String(i + 1).padStart(2, '0')}`;
      return { date, count: countByDay.get(date) ?? 0 };
    })];
  }

  get monthLabel(): string {
    const [year, month] = this.displayedMonth.split('-').map(Number);
    return new Intl.DateTimeFormat('es-PE', { month: 'long', year: 'numeric', timeZone: 'UTC' })
      .format(new Date(Date.UTC(year, month - 1, 1)));
  }

  applyDates(): void {
    if ((this.fromDate && this.toDate && this.fromDate > this.toDate) || (!!this.fromDate !== !!this.toDate)) {
      this.dateError = 'Selecciona ambas fechas y comprueba que la fecha inicial no sea posterior a la final.';
      return;
    }
    this.dateError = '';
    this.appliedFrom = this.fromDate;
    this.appliedTo = this.toDate;
    this.historyPage = 1;
    this.expandedDay = null;
    const first = this.historyDays[0];
    if (first) this.displayedMonth = first.slice(0, 7);
    else if (this.fromDate) this.displayedMonth = this.fromDate.slice(0, 7);
  }

  clearDates(): void {
    this.fromDate = this.toDate = this.appliedFrom = this.appliedTo = this.dateError = '';
    this.historyPage = 1;
    this.expandedDay = null;
    if (this.historyDays.length) this.displayedMonth = this.historyDays[0].slice(0, 7);
  }

  moveMonth(delta: number): void {
    const [year, month] = this.displayedMonth.split('-').map(Number);
    this.displayedMonth = new Date(Date.UTC(year, month - 1 + delta, 1)).toISOString().slice(0, 7);
  }

  selectDay(day: string): void {
    const index = this.historyDays.indexOf(day);
    if (index < 0) return;
    this.historyPage = Math.floor(index / this.pageSize) + 1;
    this.expandedDay = this.expandedDay === day ? null : day;
  }

  appointmentsOn(day: string): Appointment[] {
    return this.filteredHistory.filter(item => this.localDate(item.startAt) === day);
  }

  localDate(value: string): string {
    const parts = new Intl.DateTimeFormat('en-US', {
      timeZone: 'America/Lima', year: 'numeric', month: '2-digit', day: '2-digit'
    }).formatToParts(new Date(value));
    const get = (name: string) => parts.find(x => x.type === name)?.value ?? '';
    return `${get('year')}-${get('month')}-${get('day')}`;
  }

  private clampPages(): void {
    this.historyPage = Math.min(this.historyPage, this.historyPages);
    this.upcomingPage = Math.min(this.upcomingPage, this.upcomingPages);
    this.waitlistPage = Math.min(this.waitlistPage, this.waitlistPages);
    if (this.expandedDay && !this.historyDays.includes(this.expandedDay)) this.expandedDay = null;
  }

  requestCancelAppointment(item: Appointment): void {
    this.appointmentToCancel = item;
  }

  confirmCancelAppointment(): void {
    if (!this.appointmentToCancel) return;

    const id = this.appointmentToCancel.id;
    this.appointmentToCancel = undefined;

    this.api.cancelAppointment(id).subscribe({
      next: () => {
        this.showAlert('Cita cancelada', 'La cita fue cancelada correctamente.');
        this.load();
      },
      error: error => this.showAlert(
        'No se pudo cancelar la cita',
        error?.error?.message ?? 'No se pudo cancelar la cita.'
      )
    });
  }

  cancelAppointmentModal(): void {
    this.appointmentToCancel = undefined;
  }

  requestCancelWaitlist(item: WaitlistItem): void {
    this.waitlistToCancel = item;
  }

  confirmCancelWaitlist(): void {
    if (!this.waitlistToCancel) return;

    const id = this.waitlistToCancel.id;
    this.waitlistToCancel = undefined;

    this.api.cancelWaitlist(id).subscribe({
      next: response => {
        this.showAlert('Lista de espera actualizada', response.message);
        this.load();
      },
      error: error => this.showAlert(
        'No se pudo salir de la lista de espera',
        error?.error?.message ?? 'No se pudo cancelar la lista de espera.'
      )
    });
  }

  cancelWaitlistModal(): void {
    this.waitlistToCancel = undefined;
  }

  requestAttendanceResponse(
    item: Appointment,
    response: 'Confirmada' | 'NoAsistira'
  ): void {
    this.attendanceAppointment = item;
    this.attendanceResponse = response;
  }

  confirmAttendanceResponse(): void {
    if (!this.attendanceAppointment || !this.attendanceResponse) return;

    const id = this.attendanceAppointment.id;
    const response = this.attendanceResponse;

    this.attendanceAppointment = undefined;
    this.attendanceResponse = undefined;

    this.api.respondAttendance(id, response).subscribe({
      next: appointment => {
        if (response === 'Confirmada') {
          // La intención abre el pago; la asistencia se confirma al acreditarse el cobro.
          this.openPayment(appointment);
        } else {
          this.showAlert(
            'Confirmación registrada',
            'Registramos que no asistirás. La cita no ha sido cancelada automáticamente.'
          );
        }
        this.load();
      },
      error: error => this.showAlert(
        'No se pudo registrar la respuesta',
        error?.error?.message ?? 'No se pudo registrar la confirmación de asistencia.'
      )
    });
  }

  cancelAttendanceModal(): void {
    this.attendanceAppointment = undefined;
    this.attendanceResponse = undefined;
  }

  newAppointment(): void {
    this.router.navigate(['/app/book']);
  }

  reschedule(item: Appointment): void {
    if (!item.rescheduling?.canReschedule) {
      this.showAlert('No se puede reprogramar', item.rescheduling?.historyComplete
        ? `Alcanzaste el límite de ${item.rescheduling.maximum} reprogramaciones permitidas para esta cita.`
        : 'No se pudo validar el historial de reprogramaciones. Actualiza la información.');
      return;
    }
    this.router.navigate(['/app/book'], {
      queryParams: { appointmentId: item.id }
    });
  }

  isActive(item: Appointment): boolean {
    return item.status === 'Confirmada' &&
      new Date(item.startAt).getTime() > Date.now();
  }

  canRespondAttendance(item: Appointment): boolean {
    return this.isActive(item) &&
      item.attendanceStatus === 'Pendiente';
  }

  attendanceLabel(item: Appointment): string {
    switch (item.attendanceStatus) {
      case 'Confirmada': return 'Asistencia confirmada';
      case 'NoAsistira': return 'No asistirá';
      default: return item.payment ? 'Pendiente de pago' : 'Pendiente de respuesta';
    }
  }

  attendanceClass(item: Appointment): string {
    switch (item.attendanceStatus) {
      case 'Confirmada': return 'attendance-confirmed';
      case 'NoAsistira': return 'attendance-declined';
      default: return 'attendance-pending';
    }
  }

  openPayment(item: Appointment): void {
    this.paymentAppointment = item;
    this.paymentMode = 'options';
    this.paypalError = '';
    this.paypalEligible = false;
    this.cardEligible = false;
    this.cardFieldsReady = false;
    this.cardPostalCode = '';
    this.paypalSdk = undefined;
    this.paypalCheckoutSession = undefined;
    this.paypalCardSession = undefined;
    this.activeCardOrderId = '';
    const version = ++this.checkoutVersion;
    if (item.payment?.canPay) {
      setTimeout(() => this.initializePayPalCheckout(item, version));
    }
  }

  closePayment(): void {
    if (this.processingPaymentId) return;
    this.checkoutVersion++;
    this.paymentAppointment = undefined;
    this.paypalSdk = undefined;
    this.paypalCheckoutSession = undefined;
    this.paypalCardSession = undefined;
    this.activeCardOrderId = '';
  }

  showCardPayment(): void {
    if (!this.cardEligible) {
      this.paypalError = 'El pago directo con tarjeta no está habilitado para esta cuenta Sandbox de PayPal.';
      return;
    }

    this.paymentMode = 'card';
    this.paypalError = '';
    this.cardFieldsReady = false;
    this.paypalCardSession = undefined;
    setTimeout(() => this.renderCardFields());
  }

  showPaymentOptions(): void {
    this.paymentMode = 'options';
    this.paypalError = '';
    this.cardFieldsReady = false;
    this.paypalCardSession = undefined;
    this.activeCardOrderId = '';
    setTimeout(() => this.renderPayPalButton());
  }

  async submitCardPayment(): Promise<void> {
    const appointment = this.paymentAppointment;
    if (!appointment || !this.paypalCardSession || this.processingPaymentId) return;

    this.processingPaymentId = appointment.id;
    this.paypalError = '';
    try {
      if (!this.activeCardOrderId) {
        this.activeCardOrderId = await this.createSdkOrder(appointment.id, 'Tarjeta');
      }

      const options = this.cardPostalCode.trim()
        ? { billingAddress: { postalCode: this.cardPostalCode.trim() } }
        : undefined;
      const result = await this.paypalCardSession.submit(this.activeCardOrderId, options);

      if (result?.state === 'succeeded' && result?.data?.orderId) {
        await this.captureSdkOrder(result.data.orderId);
        this.activeCardOrderId = '';
      } else if (result?.state === 'canceled') {
        this.paypalError = 'La validación de la tarjeta fue cancelada. Puedes intentarlo nuevamente.';
      } else {
        this.paypalError = 'PayPal no pudo validar la tarjeta. Revisa los datos e intenta nuevamente.';
      }
    } catch (error: any) {
      this.paypalError = error?.error?.message
        ?? 'No se pudo procesar la tarjeta. Revisa los datos e intenta nuevamente.';
    } finally {
      this.processingPaymentId = '';
    }
  }

  private async initializePayPalCheckout(appointment: Appointment, version: number): Promise<void> {
    this.paypalLoading = true;
    try {
      const configuration = await firstValueFrom(this.api.paypalCheckoutConfiguration());
      await this.loadPayPalSdk(configuration.isSandbox);
      if (version !== this.checkoutVersion || this.paymentAppointment?.id !== appointment.id) return;

      const paypal = (window as any).paypal;
      this.paypalSdk = await paypal.createInstance({
        clientToken: configuration.clientToken,
        components: ['paypal-payments', 'card-fields'],
        pageType: 'checkout'
      });
      const eligibility = await this.paypalSdk.findEligibleMethods({
        currencyCode: configuration.currency,
        amount: appointment.payment?.payPalAmount?.toFixed(2)
      });
      if (version !== this.checkoutVersion) return;

      this.paypalEligible = eligibility.isEligible('paypal');
      this.cardEligible = eligibility.isEligible('advanced_cards') || eligibility.isEligible('card');
      if (this.paypalEligible) {
        await this.configurePayPalSession();
        setTimeout(() => this.renderPayPalButton());
      }
      if (!this.paypalEligible && !this.cardEligible) {
        this.paypalError = 'Esta cuenta Sandbox todavía no tiene métodos de pago elegibles.';
      }
    } catch (error: any) {
      this.paypalError = error?.error?.message
        ?? 'No se pudo cargar PayPal Sandbox. Verifica las credenciales e intenta nuevamente.';
    } finally {
      if (version === this.checkoutVersion) this.paypalLoading = false;
    }
  }

  private async configurePayPalSession(): Promise<void> {
    this.paypalCheckoutSession = await this.paypalSdk.createPayPalOneTimePaymentSession({
      onApprove: (data: any) => this.zone.run(() => this.captureSdkOrder(data.orderId)),
      onCancel: (data: any) => this.zone.run(() => this.cancelSdkOrder(data?.orderId)),
      onError: () => this.zone.run(() => {
        this.paypalError = 'PayPal no pudo completar la operación. Puedes intentarlo nuevamente.';
      })
    });
  }

  private renderPayPalButton(): void {
    if (!this.paypalCheckoutSession || this.paymentMode !== 'options') return;
    const container = document.getElementById('patient-paypal-button-container');
    if (!container) return;

    container.replaceChildren();
    const button = document.createElement('paypal-button');
    container.appendChild(button);
    button.addEventListener('click', async () => {
      const appointment = this.paymentAppointment;
      if (!appointment || this.processingPaymentId) return;

      this.zone.run(() => {
        this.processingPaymentId = appointment.id;
        this.paypalError = '';
      });
      try {
        const orderPromise = this.createSdkOrder(appointment.id, 'PayPal')
          .then(orderId => ({ orderId }));
        await this.paypalCheckoutSession.start(
          { presentationMode: 'auto' },
          orderPromise
        );
      } catch (error: any) {
        this.zone.run(() => {
          this.paypalError = error?.error?.message
            ?? 'No se pudo abrir PayPal. Revisa si el navegador bloqueó la ventana emergente.';
        });
      } finally {
        this.zone.run(() => this.processingPaymentId = '');
      }
    });
  }

  private renderCardFields(): void {
    if (!this.paypalSdk || this.paymentMode !== 'card') return;
    try {
      const numberContainer = document.getElementById('paypal-card-fields-number');
      const expiryContainer = document.getElementById('paypal-card-fields-expiry');
      const cvvContainer = document.getElementById('paypal-card-fields-cvv');
      if (!numberContainer || !expiryContainer || !cvvContainer) return;

      this.paypalCardSession = this.paypalSdk.createCardFieldsOneTimePaymentSession();
      numberContainer.replaceChildren(this.paypalCardSession.createCardFieldsComponent({
        type: 'number', placeholder: 'Número de tarjeta'
      }));
      expiryContainer.replaceChildren(this.paypalCardSession.createCardFieldsComponent({
        type: 'expiry', placeholder: 'MM/AA'
      }));
      cvvContainer.replaceChildren(this.paypalCardSession.createCardFieldsComponent({
        type: 'cvv', placeholder: 'CVV'
      }));
      this.cardFieldsReady = true;
    } catch {
      this.cardFieldsReady = false;
      this.paypalError = 'No se pudieron mostrar los campos seguros de tarjeta.';
    }
  }

  private async createSdkOrder(appointmentId: string, channel: 'PayPal' | 'Tarjeta'): Promise<string> {
    const order = await firstValueFrom(this.api.createPatientPayPalOrder(appointmentId, channel));
    return order.orderId;
  }

  private async captureSdkOrder(orderId: string): Promise<void> {
    const appointment = this.paymentAppointment;
    if (!appointment) return;

    const payment = await firstValueFrom(this.api.capturePayPal(orderId));
    const updated: Appointment = {
      ...appointment,
      payment,
      attendanceStatus: payment.status === 'Pagado'
        ? 'Confirmada'
        : appointment.attendanceStatus
    };
    this.paymentAppointment = updated;
    this.items = this.items.map(item => item.id === appointment.id ? updated : item);
    this.paypalError = '';
    if (payment.status === 'Pagado') this.load();
  }

  private async cancelSdkOrder(orderId?: string): Promise<void> {
    if (!orderId || !this.paymentAppointment) {
      this.paypalError = 'Cancelaste el proceso de pago. Puedes intentarlo nuevamente.';
      return;
    }

    try {
      const payment = await firstValueFrom(this.api.cancelPayPal(orderId));
      const appointment = this.paymentAppointment;
      const updated = { ...appointment, payment };
      this.paymentAppointment = updated;
      this.items = this.items.map(item => item.id === appointment.id ? updated : item);
    } finally {
      this.paypalError = 'Cancelaste el proceso de pago. Puedes intentarlo nuevamente.';
    }
  }

  private loadPayPalSdk(isSandbox: boolean): Promise<void> {
    if ((window as any).paypal?.createInstance) return Promise.resolve();

    const existing = document.querySelector<HTMLScriptElement>('script[data-paypal-sdk-v6]');
    if (existing) {
      return new Promise((resolve, reject) => {
        existing.addEventListener('load', () => resolve(), { once: true });
        existing.addEventListener('error', () => reject(new Error('PayPal SDK')), { once: true });
      });
    }

    return new Promise((resolve, reject) => {
      const script = document.createElement('script');
      script.dataset['paypalSdkV6'] = 'true';
      script.src = isSandbox
        ? 'https://www.sandbox.paypal.com/web-sdk/v6/core'
        : 'https://www.paypal.com/web-sdk/v6/core';
      script.async = true;
      script.onload = () => resolve();
      script.onerror = () => reject(new Error('PayPal SDK'));
      document.head.appendChild(script);
    });
  }

  paymentLabel(item: Appointment): string {
    switch (item.payment?.status) {
      case 'Pagado': return 'Pago confirmado';
      case 'EnProceso': return 'Pago pendiente en PayPal';
      case 'Fallido': return 'Pago con inconveniente';
      default: return 'Pendiente de pago';
    }
  }

  paymentClass(item: Appointment): string {
    switch (item.payment?.status) {
      case 'Pagado': return 'payment-paid';
      case 'Fallido': return 'payment-failed';
      default: return 'payment-pending';
    }
  }

  get attendanceModalTitle(): string {
    return this.attendanceResponse === 'Confirmada'
      ? 'Confirmar asistencia'
      : 'Indicar que no asistirás';
  }

  get attendanceModalConfirmText(): string {
    return this.attendanceResponse === 'Confirmada'
      ? 'Sí, asistiré'
      : 'Sí, no asistiré';
  }

  statusClass(item: Appointment): string {
    switch (item.status) {
      case 'Confirmada': return 'badge-green';
      case 'Cancelada': return 'badge-red';
      case 'Reprogramada': return 'badge-blue';
      default: return 'badge-gray';
    }
  }

  closeAlert(): void {
    this.alertTitle = '';
    this.alertMessage = '';
  }

  private showAlert(title: string, message: string): void {
    this.alertTitle = title;
    this.alertMessage = message;
  }

  feedbackByAppointment = new Map<string, PatientAppointmentFeedback>();
  feedbackAppointment?: Appointment;
  feedbackRating = 0;
  feedbackComment = '';
  feedbackSaving = false;

  readonly feedbackOptions = [
    { value: 1, emoji: '😠', label: 'Muy mala' },
    { value: 2, emoji: '🙁', label: 'Mala' },
    { value: 3, emoji: '😐', label: 'Regular' },
    { value: 4, emoji: '🙂', label: 'Buena' },
    { value: 5, emoji: '😄', label: 'Excelente' }
  ];

  canRate(item: Appointment): boolean {
    return item.status === 'Atendida' &&
      !this.feedbackByAppointment.has(item.id);
  }

  hasFeedback(item: Appointment): boolean {
    return this.feedbackByAppointment.has(item.id);
  }

  openFeedback(item: Appointment): void {
    if (!this.canRate(item)) return;

    this.feedbackAppointment = item;
    this.feedbackRating = 0;
    this.feedbackComment = '';
  }

  closeFeedback(): void {
    if (this.feedbackSaving) return;

    this.feedbackAppointment = undefined;
    this.feedbackRating = 0;
    this.feedbackComment = '';
  }

  submitFeedback(): void {
    if (!this.feedbackAppointment || this.feedbackRating < 1 ||
        this.feedbackRating > 5 || this.feedbackSaving) {
      return;
    }

    const appointmentId = this.feedbackAppointment.id;

    const payload = {
      rating: this.feedbackRating,
      comment: this.feedbackComment.trim() || null
    };

    this.feedbackSaving = true;

    this.api.createAppointmentFeedback(appointmentId, payload)
      .pipe(finalize(() => this.feedbackSaving = false))
      .subscribe({
        next: feedback => {
          this.feedbackByAppointment.set(feedback.appointmentId, feedback);

          this.feedbackAppointment = undefined;
          this.feedbackRating = 0;
          this.feedbackComment = '';

          this.showAlert(
            'Valoración registrada',
            'Gracias por compartir tu experiencia. Tu valoración fue registrada correctamente.'
          );
        },
        error: error => {
          this.showAlert(
            'No se pudo registrar la valoración',
            error?.error?.message ?? 'Ocurrió un error al registrar tu valoración.'
          );
        }
      });
  }

  followUpByAppointment = new Map<string, PatientFollowUpPlan>();
  selectedFollowUpPlan?: PatientFollowUpPlan;

  hasFollowUpPlan(item: Appointment): boolean {
    return this.followUpByAppointment.has(item.id);
  }

  openFollowUpPlan(item: Appointment): void {
    this.selectedFollowUpPlan = this.followUpByAppointment.get(item.id);
  }

  closeFollowUpPlan(): void {
    this.selectedFollowUpPlan = undefined;
  }
}
