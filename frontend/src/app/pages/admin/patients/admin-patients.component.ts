import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { finalize } from 'rxjs';
import { ListPagerComponent } from '../../../shared/list-pager/list-pager.component';
import { ConfirmModalComponent } from '../confirm-modal/confirm-modal.component';

interface AdminPatient {
  id: string;
  dni: string;
  fullName: string;
  email: string;
  phone: string | null;
  createdAt: string;
  isActive: boolean;
  appointmentCount: number;
}

/** HU-31: lista de pacientes con filtros y exportación a Excel (solo datos operativos). */
@Component({
  selector: 'app-admin-patients',
  standalone: true,
  imports: [CommonModule, FormsModule, ListPagerComponent, ConfirmModalComponent],
  templateUrl: './admin-patients.component.html',
  styleUrls: ['../admin.css', './admin-patients.component.css']
})
export class AdminPatientsComponent implements OnInit {
  readonly pageSize = 10;
  patients: AdminPatient[] = [];
  page = 1;
  loading = false;
  exporting = false;
  confirmingExport = false;
  error = '';

  // Filtros
  search = '';
  status = '';
  from = '';
  to = '';

  constructor(private readonly http: HttpClient) {}

  get pageRows(): AdminPatient[] {
    const start = (this.page - 1) * this.pageSize;
    return this.patients.slice(start, start + this.pageSize);
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    if (!this.validDates()) return;
    this.loading = true;
    this.error = '';
    this.http.get<AdminPatient[]>('/api/admin/patients', { params: this.params() })
      .pipe(finalize(() => this.loading = false))
      .subscribe({
        next: list => {
          this.patients = list;
          this.page = 1;
        },
        error: error => this.error = error?.error?.message ?? 'No se pudo cargar la lista de pacientes.'
      });
  }

  clear(): void {
    this.search = '';
    this.status = '';
    this.from = '';
    this.to = '';
    this.load();
  }

  /** Descarga un Excel con los mismos pacientes de la lista filtrada. */
  export(): void {
    if (this.exporting) return;
    if (!this.validDates()) {
      this.confirmingExport = false;
      return;
    }
    this.exporting = true;
    this.error = '';
    this.http.get('/api/admin/patients/export', { params: this.params(), responseType: 'blob', observe: 'response' })
      .pipe(finalize(() => this.exporting = false))
      .subscribe({
        next: response => {
          const name = /filename="?([^";]+)"?/.exec(response.headers.get('content-disposition') ?? '')?.[1] ?? 'pacientes.xlsx';
          const url = URL.createObjectURL(response.body!);
          const link = document.createElement('a');
          link.href = url;
          link.download = name;
          link.click();
          URL.revokeObjectURL(url);
          this.confirmingExport = false;
        },
        error: () => {
          this.confirmingExport = false;
          this.error = 'No se pudo generar el archivo. Intenta otra vez.';
        }
      });
  }

  private validDates(): boolean {
    if (this.from && this.to && this.to < this.from) {
      this.error = 'La fecha "Hasta" no puede ser anterior a "Desde".';
      return false;
    }
    return true;
  }

  private params(): HttpParams {
    let params = new HttpParams();
    if (this.search.trim()) params = params.set('search', this.search.trim());
    if (this.status) params = params.set('status', this.status);
    if (this.from) params = params.set('from', this.from);
    if (this.to) params = params.set('to', this.to);
    return params;
  }
}
