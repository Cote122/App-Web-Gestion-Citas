import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { finalize } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import { AdminSpecialty } from '../../../models/models';

interface StatusTotals {
  total: number;
  confirmadas: number;
  atendidas: number;
  canceladas: number;
  reprogramadas: number;
}

interface SpecialtyTotals {
  specialtyId: string;
  specialtyName: string;
  totals: StatusTotals;
}

interface AppointmentStatistics {
  from: string;
  to: string;
  totals: StatusTotals;
  bySpecialty: SpecialtyTotals[];
}

type StatusKey = Exclude<keyof StatusTotals, 'total'>;

/** HU-30 (estadísticas de citas) y HU-29 (supervisión por especialidad). Solo totales, sin datos clínicos. */
@Component({
  selector: 'app-admin-statistics',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './admin-statistics.component.html',
  styleUrls: ['../admin.css', './admin-statistics.component.css']
})
export class AdminStatisticsComponent implements OnInit {
  // Estados en el orden en que se muestran (anillos y mapa de calor). rgb = color del estado.
  readonly statuses: { key: StatusKey; label: string; tone: string; rgb: string }[] = [
    { key: 'confirmadas', label: 'Programadas', tone: 'blue', rgb: '59, 130, 214' },
    { key: 'atendidas', label: 'Atendidas', tone: 'green', rgb: '46, 167, 91' },
    { key: 'canceladas', label: 'Canceladas', tone: 'red', rgb: '217, 83, 79' },
    { key: 'reprogramadas', label: 'Reprogramadas', tone: 'orange', rgb: '224, 138, 30' }
  ];

  specialties: AdminSpecialty[] = [];
  data: AppointmentStatistics | null = null;
  loading = false;
  error = '';

  // Filtros: por defecto, el mes actual.
  from = '';
  to = '';
  specialtyId = '';

  constructor(private readonly http: HttpClient, private readonly api: ApiService) {}

  ngOnInit(): void {
    this.setCurrentMonth();
    this.api.adminSpecialties().subscribe({ next: list => this.specialties = list, error: () => this.specialties = [] });
    this.load();
  }

  setCurrentMonth(): void {
    const now = new Date();
    this.from = this.toIso(new Date(now.getFullYear(), now.getMonth(), 1));
    this.to = this.toIso(new Date(now.getFullYear(), now.getMonth() + 1, 0));
  }

  /**
   * Mapa de calor: el color de la celda es más intenso cuanto más citas tiene,
   * comparado con la celda más alta de esa misma columna.
   */
  heat(value: number, key: StatusKey, rgb: string): string {
    if (!this.data || !value) return 'transparent';
    const max = Math.max(...this.data.bySpecialty.map(row => row.totals[key]));
    const alpha = 0.14 + 0.56 * (value / max);
    return `rgba(${rgb}, ${alpha.toFixed(2)})`;
  }

  /** Celdas muy intensas llevan el número en blanco para que se lea. */
  isStrong(value: number, key: StatusKey): boolean {
    if (!this.data || !value) return false;
    const max = Math.max(...this.data.bySpecialty.map(row => row.totals[key]));
    return value / max > 0.75;
  }

  load(): void {
    if (!this.from || !this.to) {
      this.error = 'Elige las fechas "Desde" y "Hasta".';
      return;
    }
    if (this.to < this.from) {
      this.error = 'La fecha "Hasta" no puede ser anterior a "Desde".';
      return;
    }

    let params = new HttpParams().set('from', this.from).set('to', this.to);
    if (this.specialtyId) params = params.set('specialtyId', this.specialtyId);

    this.loading = true;
    this.error = '';
    this.http.get<AppointmentStatistics>('/api/admin/statistics', { params })
      .pipe(finalize(() => this.loading = false))
      .subscribe({
        next: data => this.data = data,
        error: error => {
          this.data = null;
          this.error = error?.error?.message ?? 'No se pudieron cargar las estadísticas.';
        }
      });
  }

  /** Porcentaje entero de una parte sobre el total (0 si no hay citas). */
  percent(part: number, total: number): number {
    return total ? Math.round((part / total) * 100) : 0;
  }

  /** Ancho exacto de cada tramo de la barra (sin redondear, para que sume 100 %). */
  width(part: number, total: number): string {
    return total ? `${(part / total) * 100}%` : '0%';
  }

  /** "2026-12-01" → "01/12/2026" (sin pasar por Date, para que la zona horaria no cambie el día). */
  formatDate(iso: string): string {
    const [year, month, day] = iso.split('-');
    return `${day}/${month}/${year}`;
  }

  private toIso(date: Date): string {
    const month = String(date.getMonth() + 1).padStart(2, '0');
    const day = String(date.getDate()).padStart(2, '0');
    return `${date.getFullYear()}-${month}-${day}`;
  }
}
