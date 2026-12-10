import { Component, OnInit } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { finalize, forkJoin } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import { CashierDailySummary, CashierPayment, PayPalLink } from '../../../models/models';
import { AlertModalComponent } from '../../../shared/alert-modal/alert-modal.component';

@Component({
  selector: 'app-cashier-payments',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe, AlertModalComponent],
  templateUrl: './cashier-payments.component.html',
  styleUrl: './cashier-payments.component.css'
})
export class CashierPaymentsComponent implements OnInit {
  readonly pageSize = 8;
  items: CashierPayment[] = [];
  summary?: CashierDailySummary;
  loading = false;
  processingId = '';
  search = '';
  status = '';
  page = 1;

  generatedLink?: PayPalLink;
  copied = false;
  cashPayment?: CashierPayment;
  cashNotes = '';
  receiptPayment?: CashierPayment;
  receiptEmail = '';
  refundPayment?: CashierPayment;
  refundReason = '';
  alertTitle = '';
  alertMessage = '';

  constructor(private readonly api: ApiService) {}

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading = true;
    forkJoin({
      items: this.api.cashierPayments(this.search, this.status),
      summary: this.api.cashierDailySummary()
    })
      .pipe(finalize(() => this.loading = false))
      .subscribe({
        next: result => {
          this.items = result.items;
          this.summary = result.summary;
          this.page = Math.min(this.page, this.pages);
        },
        error: error => this.showAlert('No se pudieron cargar los pagos', error?.error?.message ?? 'Intenta nuevamente.')
      });
  }

  applyFilters(): void { this.page = 1; this.load(); }
  clearFilters(): void { this.search = ''; this.status = ''; this.page = 1; this.load(); }

  get pages(): number { return Math.max(1, Math.ceil(this.items.length / this.pageSize)); }
  get visibleItems(): CashierPayment[] {
    return this.items.slice((this.page - 1) * this.pageSize, this.page * this.pageSize);
  }

  generateLink(item: CashierPayment): void {
    this.processingId = item.id;
    this.api.cashierCreatePayPalLink(item.id)
      .pipe(finalize(() => this.processingId = ''))
      .subscribe({
        next: link => {
          this.generatedLink = link;
          this.copied = false;
          this.load();
        },
        error: error => this.showAlert('No se pudo generar el enlace', error?.error?.message ?? 'PayPal no respondió correctamente.')
      });
  }

  verify(item: CashierPayment): void {
    this.processingId = item.id;
    this.api.cashierVerifyPayPal(item.id)
      .pipe(finalize(() => this.processingId = ''))
      .subscribe({
        next: payment => {
          this.showAlert(
            payment.status === 'Pagado' ? 'Pago confirmado' : 'Validación completada',
            payment.status === 'Pagado'
              ? `PayPal confirmó el pago. Comprobante ${payment.receiptNumber}.`
              : `La orden continúa con estado ${payment.status}.`
          );
          this.load();
        },
        error: error => {
          this.showAlert('PayPal reportó un inconveniente', error?.error?.message ?? 'No se pudo validar la orden.');
          this.load();
        }
      });
  }

  requestCash(item: CashierPayment): void {
    this.cashPayment = item;
    this.cashNotes = '';
  }

  confirmCash(): void {
    if (!this.cashPayment) return;
    const id = this.cashPayment.id;
    this.processingId = id;
    this.api.cashierRegisterCash(id, this.cashNotes.trim() || null)
      .pipe(finalize(() => this.processingId = ''))
      .subscribe({
        next: payment => {
          this.cashPayment = undefined;
          this.showAlert('Pago en efectivo registrado', `Se generó el comprobante ${payment.receiptNumber}.`);
          this.load();
        },
        error: error => this.showAlert('No se pudo registrar el efectivo', error?.error?.message ?? 'Intenta nuevamente.')
      });
  }

  requestReceiptResend(item: CashierPayment): void {
    this.receiptPayment = item;
    this.receiptEmail = item.patientEmail;
  }

  confirmReceiptResend(): void {
    if (!this.receiptPayment || !this.receiptEmail.trim()) return;
    const id = this.receiptPayment.id;
    this.processingId = id;
    this.api.cashierResendPaymentReceipt(id, this.receiptEmail.trim())
      .pipe(finalize(() => this.processingId = ''))
      .subscribe({
        next: result => {
          this.receiptPayment = undefined;
          this.showAlert(
            result.type === 'Refund'
              ? 'Constancia de devolución agregada a la cola'
              : 'Constancia de pago agregada a la cola',
            `${result.message} Se enviará a ${result.email}.`
          );
        },
        error: error => this.showAlert(
          'No se pudo reenviar la constancia',
          error?.error?.message ?? 'Verifica el correo e intenta nuevamente.'
        )
      });
  }

  requestRefund(item: CashierPayment): void {
    this.refundPayment = item;
    this.refundReason = item.refundReason ?? '';
  }

  confirmRefund(): void {
    if (!this.refundPayment || !this.refundReason.trim()) return;
    const id = this.refundPayment.id;
    this.processingId = id;
    this.api.cashierRefundPayment(id, this.refundReason.trim())
      .pipe(finalize(() => this.processingId = ''))
      .subscribe({
        next: payment => {
          this.refundPayment = undefined;
          this.showAlert(
            payment.refundStatus === 'Completado' ? 'Extorno completado' : 'Extorno en proceso',
            payment.refundStatus === 'Completado'
              ? `Se registró la devolución ${payment.refundNumber} y se enviará la constancia por correo.`
              : 'PayPal está procesando la devolución. El estado se actualizará automáticamente.'
          );
          this.load();
        },
        error: error => {
          this.refundPayment = undefined;
          this.showAlert('No se pudo completar el extorno', error?.error?.message ?? 'Intenta nuevamente.');
          this.load();
        }
      });
  }

  async copyLink(): Promise<void> {
    if (!this.generatedLink) return;
    try {
      await navigator.clipboard.writeText(this.generatedLink.approvalUrl);
      this.copied = true;
    } catch {
      this.showAlert('No se pudo copiar', 'Selecciona el enlace y cópialo manualmente.');
    }
  }

  statusLabel(item: CashierPayment): string {
    if (item.refundStatus === 'Completado') return 'Reembolsado';
    if (item.refundStatus === 'Pendiente') return 'Extorno en proceso';
    switch (item.status) {
      case 'Pagado': return 'Pagado';
      case 'EnProceso': return 'En proceso';
      case 'Fallido': return 'Con error';
      default: return 'Pendiente';
    }
  }

  statusClass(item: CashierPayment): string {
    if (item.refundStatus === 'Completado') return 'refunded';
    if (item.refundStatus === 'Pendiente') return 'processing';
    switch (item.status) {
      case 'Pagado': return 'paid';
      case 'Fallido': return 'failed';
      case 'EnProceso': return 'processing';
      default: return 'pending';
    }
  }

  channelLabel(item: CashierPayment): string {
    switch (item.channel) {
      case 'Tarjeta': return 'Tarjeta vía PayPal';
      case 'PayPal': return 'Cuenta PayPal';
      case 'Efectivo': return 'Efectivo';
      default: return 'Por definir';
    }
  }

  closeAlert(): void { this.alertTitle = ''; this.alertMessage = ''; }
  private showAlert(title: string, message: string): void { this.alertTitle = title; this.alertMessage = message; }
}
