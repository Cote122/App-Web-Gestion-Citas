import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { finalize } from 'rxjs';
import { ListPagerComponent } from '../../../shared/list-pager/list-pager.component';

interface AuditLog {
  id: string;
  createdAt: string;
  userName: string | null;
  userRole: string | null;
  category: string;
  action: string;
  detail: string;
}

interface AuditPage {
  items: AuditLog[];
  total: number;
  page: number;
  pageSize: number;
}

/** HU-33: bitácora de auditoría (solo lectura, solo Administrador). */
@Component({
  selector: 'app-admin-audit',
  standalone: true,
  imports: [CommonModule, FormsModule, ListPagerComponent],
  templateUrl: './admin-audit.component.html',
  styleUrls: ['../admin.css', './admin-audit.component.css']
})
export class AdminAuditComponent implements OnInit {
  logs: AuditLog[] = [];
  categories: string[] = [];
  total = 0;
  page = 1;
  pageSize = 15;
  loading = false;
  error = '';

  // Filtros: por defecto, los últimos 7 días.
  from = AdminAuditComponent.peruDate(-6);
  to = AdminAuditComponent.peruDate(0);
  category = '';
  search = '';

  constructor(private readonly http: HttpClient) {}

  ngOnInit(): void {
    this.http.get<string[]>('/api/admin/audit/categories').subscribe({ next: list => this.categories = list });
    this.load(1);
  }

  load(page = 1): void {
    if (this.from && this.to && this.to < this.from) {
      this.error = 'La fecha "Hasta" no puede ser anterior a "Desde".';
      return;
    }
    this.loading = true;
    this.error = '';

    let params = new HttpParams().set('page', page);
    if (this.from) params = params.set('from', this.from);
    if (this.to) params = params.set('to', this.to);
    if (this.category) params = params.set('category', this.category);
    if (this.search.trim()) params = params.set('search', this.search.trim());

    this.http.get<AuditPage>('/api/admin/audit', { params })
      .pipe(finalize(() => this.loading = false))
      .subscribe({
        next: result => {
          this.logs = result.items;
          this.total = result.total;
          this.page = result.page;
          this.pageSize = result.pageSize;
        },
        error: error => this.error = error?.error?.message ?? 'No se pudo cargar la bitácora.'
      });
  }

  clear(): void {
    this.from = AdminAuditComponent.peruDate(-6);
    this.to = AdminAuditComponent.peruDate(0);
    this.category = '';
    this.search = '';
    this.load(1);
  }

  isFailure(log: AuditLog): boolean {
    return log.action.toLowerCase().includes('fallido');
  }

  /** Clase de color para cada tipo de acción. */
  tone(category: string): string {
    const index = this.categories.indexOf(category);
    return `tone-${index < 0 ? 0 : index % 9}`;
  }

  /** Fecha yyyy-MM-dd en hora de Perú, desplazada en días. */
  private static peruDate(offsetDays: number): string {
    const date = new Date(Date.now() + offsetDays * 86_400_000);
    return new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Lima' }).format(date);
  }
}
