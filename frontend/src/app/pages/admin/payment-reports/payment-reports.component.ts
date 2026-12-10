import { CommonModule } from '@angular/common';
import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { finalize } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import { AdminPaymentReport, PaymentChannel } from '../../../models/models';
import { AlertModalComponent } from '../../../shared/alert-modal/alert-modal.component';

type ReportPeriod = 'day' | 'week' | 'month' | 'year' | 'custom';

@Component({
  selector: 'app-payment-reports',
  standalone: true,
  imports: [CommonModule, FormsModule, AlertModalComponent],
  templateUrl: './payment-reports.component.html',
  styleUrl: './payment-reports.component.css'
})
export class PaymentReportsComponent implements OnInit {
  report?: AdminPaymentReport;
  loading = false;
  period: ReportPeriod = 'day';
  from = this.peruToday();
  to = this.peruToday();
  alertMessage = '';

  constructor(private readonly api: ApiService) {}

  ngOnInit(): void { this.load(); }

  selectPeriod(period: Exclude<ReportPeriod, 'custom'>): void {
    this.period = period;
    const today = this.peruToday();
    this.to = today;
    if (period === 'day') this.from = today;
    if (period === 'week') this.from = this.startOfWeek(today);
    if (period === 'month') this.from = `${today.slice(0, 7)}-01`;
    if (period === 'year') this.from = `${today.slice(0, 4)}-01-01`;
    this.load();
  }

  load(): void {
    if (!this.from || !this.to || this.from > this.to) {
      this.alertMessage = 'La fecha inicial no puede ser posterior a la fecha final.';
      return;
    }

    this.loading = true;
    this.api.adminPaymentReport(this.from, this.to)
      .pipe(finalize(() => this.loading = false))
      .subscribe({
        next: report => this.report = report,
        error: error => this.alertMessage = error?.error?.message ?? 'No se pudo generar el reporte de ingresos.'
      });
  }

  channelTotal(channel: PaymentChannel): number {
    return this.report?.byChannel.find(x => x.channel === channel)?.total ?? 0;
  }

  channelCount(channel: PaymentChannel): number {
    return this.report?.byChannel.find(x => x.channel === channel)?.paymentsCount ?? 0;
  }

  channelRefund(channel: PaymentChannel): number {
    return this.report?.byChannel.find(x => x.channel === channel)?.refundTotal ?? 0;
  }

  channelNet(channel: PaymentChannel): number {
    return this.report?.byChannel.find(x => x.channel === channel)?.netTotal ?? 0;
  }

  refundStatusLabel(status: 'Pendiente' | 'Completado' | 'Fallido'): string {
    if (status === 'Completado') return 'Completado';
    if (status === 'Fallido') return 'Fallido';
    return 'Pendiente';
  }

  channelLabel(channel: PaymentChannel): string {
    if (channel === 'Tarjeta') return 'Tarjeta vía PayPal';
    if (channel === 'PayPal') return 'Cuenta PayPal';
    if (channel === 'Efectivo') return 'Efectivo';
    return channel;
  }

  formatDate(value: string): string {
    const [year, month, day] = value.split('-');
    return `${day}/${month}/${year}`;
  }

  private peruToday(): string {
    return new Date(Date.now() - 5 * 60 * 60 * 1000).toISOString().slice(0, 10);
  }

  private startOfWeek(value: string): string {
    const date = new Date(`${value}T00:00:00Z`);
    const day = date.getUTCDay() || 7;
    date.setUTCDate(date.getUTCDate() - day + 1);
    return date.toISOString().slice(0, 10);
  }
}
