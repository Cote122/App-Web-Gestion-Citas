import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { finalize, forkJoin } from 'rxjs';

import { ApiService } from '../../../core/api.service';
import {
  AdminAppointmentFeedbackFilters,
  AdminAppointmentFeedbackItem,
  AdminAppointmentFeedbackSummary
} from '../../../models/models';

import { ListPagerComponent } from '../../../shared/list-pager/list-pager.component';

interface ProfessionalOption {
  id: string;
  fullName: string;
}

interface PatientOption {
  id: string;
  fullName: string;
  dni: string;
}

@Component({
  selector: 'app-admin-appointment-feedback',
  standalone: true,
  imports: [CommonModule, FormsModule, ListPagerComponent],
  templateUrl: './appointment-feedback.component.html',
  styleUrls: ['../admin.css', './appointment-feedback.component.css']
})
export class AdminAppointmentFeedbackComponent implements OnInit {

  feedbacks: AdminAppointmentFeedbackItem[] = [];

  professionals: ProfessionalOption[] = [];
  patients: PatientOption[] = [];

  summary?: AdminAppointmentFeedbackSummary;

  total = 0;
  page = 1;
  pageSize = 15;

  loading = false;
  error = '';

  from = '';
  to = '';
  rating = '';
  professionalId = '';
  patientId = '';

  readonly ratingOptions = [
    { value: 1, emoji: '😠', label: 'Muy mala' },
    { value: 2, emoji: '🙁', label: 'Mala' },
    { value: 3, emoji: '😐', label: 'Regular' },
    { value: 4, emoji: '🙂', label: 'Buena' },
    { value: 5, emoji: '😄', label: 'Excelente' }
  ];

  constructor(private readonly api: ApiService) {}

  ngOnInit(): void {
    this.loadFilterOptions();
    this.load(1);
  }

  private loadFilterOptions(): void {
    this.api.adminProfessionals().subscribe({
      next: result => {
        this.professionals = result
          .map(item => ({
            id: item.id,
            fullName: item.fullName
          }))
          .sort((a, b) => a.fullName.localeCompare(b.fullName));
      }
    });

    this.api.adminUsers().subscribe({
      next: result => {
        this.patients = result
          .filter(item => item.role === 'Paciente')
          .map(item => ({
            id: item.id,
            fullName: item.fullName,
            dni: item.dni
          }))
          .sort((a, b) => a.fullName.localeCompare(b.fullName));
      }
    });
  }

  load(page = 1): void {
    if (this.from && this.to && this.to < this.from) {
      this.error = 'La fecha "Hasta" no puede ser anterior a "Desde".';
      return;
    }

    this.loading = true;
    this.error = '';

    const filters = this.getFilters();

    forkJoin({
      result: this.api.adminAppointmentFeedback({
        ...filters,
        page,
        pageSize: this.pageSize
      }),
      summary: this.api.adminAppointmentFeedbackSummary(filters)
    })
      .pipe(finalize(() => this.loading = false))
      .subscribe({
        next: response => {
          this.feedbacks = response.result.items;
          this.total = response.result.totalItems;
          this.page = response.result.page;
          this.pageSize = response.result.pageSize;
          this.summary = response.summary;
        },
        error: error => {
          this.error = error?.error?.message ??
            'No se pudieron cargar las valoraciones.';
        }
      });
  }

  private getFilters(): AdminAppointmentFeedbackFilters {
    return {
      from: this.from || undefined,
      to: this.to || undefined,
      rating: this.rating ? Number(this.rating) : undefined,
      professionalId: this.professionalId || undefined,
      patientId: this.patientId || undefined
    };
  }

  clear(): void {
    this.from = '';
    this.to = '';
    this.rating = '';
    this.professionalId = '';
    this.patientId = '';

    this.load(1);
  }

  ratingEmoji(rating: number): string {
    return this.ratingOptions.find(x => x.value === rating)?.emoji ?? '—';
  }

  ratingLabel(rating: number): string {
    return this.ratingOptions.find(x => x.value === rating)?.label ?? 'Sin puntuación';
  }

  distributionPercent(count: number): number {
    if (!this.summary?.totalFeedbacks) return 0;

    return (count / this.summary.totalFeedbacks) * 100;
  }
}