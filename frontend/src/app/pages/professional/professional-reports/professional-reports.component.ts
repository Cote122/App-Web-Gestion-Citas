
import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize } from 'rxjs';

import { ApiService } from '../../../core/api.service';
import { AuthService } from '../../../core/auth.service';
import { ProfessionalAttentionReportResponse } from '../../../models/models';
import { ListPagerComponent } from '../../../shared/list-pager/list-pager.component';

type QuickPeriod =
  | 'today'
  | 'week'
  | 'month'
  | 'previousMonth'
  | 'year';

type ExportFormat = 'xlsx' | 'pdf';

@Component({
  selector: 'app-professional-reports',
  standalone: true,
  imports: [CommonModule, DatePipe, FormsModule, ListPagerComponent],
  templateUrl: './professional-reports.component.html',
  styleUrl: './professional-reports.component.css'
})
export class ProfessionalReportsComponent implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  readonly pageSize = 10;

  private requestVersion = 0;

  startDate = '';
  endDate = '';
  page = 1;

  activeQuickPeriod: QuickPeriod | null = 'year';

  report: ProfessionalAttentionReportResponse | null = null;
  loading = false;
  exporting: ExportFormat | null = null;
  error = '';
  dateError = '';

  get professionalName(): string {
    return this.auth.user()?.fullName ?? 'Profesional';
  }

  ngOnInit(): void {
    // Al ingresar se muestra automáticamente la actividad del año actual.
    this.applyQuickPeriod('year');
  }

  applyQuickPeriod(period: QuickPeriod): void {
    const today = this.getPeruTodayAsUtcDate();

    let start: Date;
    let end: Date;

    switch (period) {
      case 'today':
        start = new Date(today);
        end = new Date(today);
        break;

      case 'week': {
        const daysSinceMonday = (today.getUTCDay() + 6) % 7;

        start = new Date(today);
        start.setUTCDate(start.getUTCDate() - daysSinceMonday);

        end = new Date(start);
        end.setUTCDate(end.getUTCDate() + 6);
        break;
      }

      case 'previousMonth': {
        const year = today.getUTCFullYear();
        const month = today.getUTCMonth();

        start = new Date(Date.UTC(year, month - 1, 1));
        end = new Date(Date.UTC(year, month, 0));
        break;
      }

      case 'year':
        start = new Date(Date.UTC(today.getUTCFullYear(), 0, 1));
        end = new Date(today);
        break;

      case 'month':
      default: {
        const year = today.getUTCFullYear();
        const month = today.getUTCMonth();

        start = new Date(Date.UTC(year, month, 1));
        end = new Date(Date.UTC(year, month + 1, 0));
        break;
      }
    }

    this.startDate = this.toDateKey(start);
    this.endDate = this.toDateKey(end);

    this.activeQuickPeriod = period;
    this.dateError = '';

    this.page = 1;
    this.loadPage();
  }

  onCustomDateChange(): void {
    this.activeQuickPeriod = null;

    // Esperamos a que ambas fechas estén seleccionadas.
    if (!this.startDate || !this.endDate) {
      this.dateError = '';
      return;
    }

    if (!this.validatePeriod()) {
      return;
    }

    this.page = 1;
    this.loadPage();
  }

  changePage(page: number): void {
    if (page < 1 || !this.report || page === this.page) {
      return;
    }

    this.page = page;
    this.loadPage();
  }

  exportReport(format: ExportFormat): void {
    const currentReport = this.report;

    if (!currentReport || currentReport.totalRecords === 0 || this.exporting) {
      return;
    }

    this.error = '';

    // El PDF se obtiene utilizando la impresión nativa del navegador.
    if (format === 'pdf') {
      window.print();
      return;
    }

    // El Excel se genera en el backend.
    this.exporting = 'xlsx';

    this.api.downloadProfessionalAttentionReport(
      currentReport.startDate,
      currentReport.endDate
    )
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.exporting = null)
      )
      .subscribe({
        next: blob => this.downloadFile(blob, currentReport, 'xlsx'),
        error: err => {
          this.error = this.getApiErrorMessage(
            err,
            'No se pudo generar el archivo Excel.'
          );
        }
      });
  }

  private loadPage(): void {
    const currentRequest = ++this.requestVersion;

    this.loading = true;
    this.error = '';

    this.api.professionalAttentionReport(
      this.startDate,
      this.endDate,
      this.page,
      this.pageSize
    )
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => {
          if (currentRequest === this.requestVersion) {
            this.loading = false;
          }
        })
      )
      .subscribe({
        next: result => {
          if (currentRequest === this.requestVersion) {
            this.report = result;
          }
        },
        error: err => {
          if (currentRequest === this.requestVersion) {
            this.error = this.getApiErrorMessage(
              err,
              'No se pudo generar el reporte de atenciones.'
            );
          }
        }
      });
  }

  private validatePeriod(): boolean {
    if (!this.startDate || !this.endDate) {
      this.dateError = 'Selecciona una fecha de inicio y una fecha de fin.';
      return false;
    }

    if (this.startDate > this.endDate) {
      this.dateError = 'La fecha de inicio no puede ser posterior a la fecha de fin.';
      return false;
    }

    this.dateError = '';
    return true;
  }

  private getApiErrorMessage(error: unknown, fallback: string): string {
    const httpError = error as {
      status?: number;
      error?: unknown;
    };

    const body = httpError?.error;

    if (typeof body === 'string' && body.trim()) {
      return body;
    }

    if (body && typeof body === 'object') {
      const response = body as Record<string, unknown>;

      for (const key of ['message', 'detail', 'title']) {
        const value = response[key];

        if (typeof value === 'string' && value.trim()) {
          return value;
        }
      }
    }

    return httpError?.status
      ? `${fallback} (HTTP ${httpError.status}).`
      : fallback;
  }

  private getPeruTodayAsUtcDate(): Date {
    const parts = new Intl.DateTimeFormat('en-US', {
      timeZone: 'America/Lima',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit'
    }).formatToParts(new Date());

    const get = (type: string) =>
      parts.find(part => part.type === type)?.value ?? '';

    const year = Number(get('year'));
    const month = Number(get('month'));
    const day = Number(get('day'));

    return new Date(Date.UTC(year, month - 1, day));
  }

  formatDateOnly(value: string): string {
    const [year, month, day] = value.split('-');

    return year && month && day
      ? `${day}/${month}/${year}`
      : value;
  }

  private toDateKey(date: Date): string {
    const year = date.getUTCFullYear();
    const month = String(date.getUTCMonth() + 1).padStart(2, '0');
    const day = String(date.getUTCDate()).padStart(2, '0');

    return `${year}-${month}-${day}`;
  }

  private downloadFile(
    blob: Blob,
    report: ProfessionalAttentionReportResponse,
    format: ExportFormat
  ): void {
    const url = window.URL.createObjectURL(blob);
    const anchor = document.createElement('a');

    anchor.href = url;
    anchor.download =
      `reporte-atenciones-${report.startDate}-${report.endDate}.${format}`;

    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();

    window.setTimeout(() => window.URL.revokeObjectURL(url), 1000);
  }
}
