import { Component, input, output, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { finalize } from 'rxjs';

import { ApiService } from '../../core/api.service';
import { MedicalRecord, ProfessionalFollowUpPlan } from '../../models/models';

@Component({
  selector: 'app-medical-record-form',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './medical-record-form.component.html',
  styleUrl: './medical-record-form.component.css'
})
export class MedicalRecordFormComponent implements OnInit {

  appointmentId = input.required<string>();
  patientId = input.required<string>();
  professionalId = input.required<string>();

  readonly = input(false);

  close = output<void>();

  record: Partial<MedicalRecord> = {
    attentionDate: this.getToday(),
    reason: '',
    observations: '',
    diagnosis: '',
    recommendations: ''
  };

  loading = false;
  loadingRecord = false;
  error = '';

  followUpPlan?: ProfessionalFollowUpPlan;
  followUpContent = '';
  followUpNextControlDate = '';
  followUpVisibleToPatient = false;
  followUpLoading = false;
  followUpSaving = false;
  followUpError = '';
  followUpSuccess = '';

  constructor(private readonly api: ApiService) {}

  ngOnInit(): void {
    if (this.readonly()) {
      this.loadExistingRecord();
      this.loadFollowUpPlan();
    }
  }

  private getToday(): string {
    const now = new Date();

    const localDate = new Date(
      now.getTime() - now.getTimezoneOffset() * 60000
    );

    return localDate.toISOString().split('T')[0];
  }

  loadExistingRecord(): void {
    this.loadingRecord = true;
    this.error = '';

    this.api.getMedicalRecordByAppointment(this.appointmentId())
      .pipe(finalize(() => this.loadingRecord = false))
      .subscribe({
        next: data => {
          this.record = {
            attentionDate: data.attentionDate
              ? data.attentionDate.split('T')[0]
              : '',
            reason: data.reason ?? '',
            observations: data.observations ?? '',
            diagnosis: data.diagnosis ?? '',
            recommendations: data.recommendations ?? ''
          };
        },
        error: err => {
          this.error = err?.error?.message ??
            'No se pudo cargar el registro médico.';
        }
      });
  }

  loadFollowUpPlan(): void {
    this.followUpLoading = true;
    this.followUpError = '';

    this.api.professionalFollowUpPlan(this.appointmentId())
      .pipe(finalize(() => this.followUpLoading = false))
      .subscribe({
        next: plan => {
          this.followUpPlan = plan ?? undefined;
          this.followUpContent = plan?.content ?? '';
          this.followUpNextControlDate = plan?.nextControlDate ?? '';
          this.followUpVisibleToPatient = plan?.isVisibleToPatient ?? false;
        },
        error: err => {
          this.followUpError = err?.error?.message ??
            'No se pudo cargar el plan de seguimiento.';
        }
      });
  }

  save(): void {
    // Evitamos cualquier intento de guardar en modo lectura.
    if (this.readonly()) return;

    if (
      !this.record.attentionDate ||
      !this.record.reason?.trim() ||
      !this.record.diagnosis?.trim()
    ) {
      this.error = 'Completa los campos obligatorios antes de continuar.';
      return;
    }

    this.loading = true;
    this.error = '';

    const payload = {
      appointmentId: this.appointmentId(),
      patientId: this.patientId(),
      professionalId: this.professionalId(),
      attentionDate: `${this.record.attentionDate}T00:00:00-05:00`,
      reason: this.record.reason.trim(),
      observations: this.record.observations?.trim() ?? '',
      diagnosis: this.record.diagnosis.trim(),
      recommendations: this.record.recommendations?.trim() ?? ''
    };

    this.api.createMedicalRecord(payload)
      .pipe(finalize(() => this.loading = false))
      .subscribe({
        next: () => this.close.emit(),
        error: err => {
          this.error = err?.error?.message ??
            'No se pudo registrar la atención médica.';
        }
      });
  }

  saveFollowUpPlan(): void {
    const content = this.followUpContent.trim();

    if (!content) {
      this.followUpError = 'Ingresa las recomendaciones o acciones de seguimiento.';
      return;
    }

    if (content.length > 2000) {
      this.followUpError = 'El plan no puede superar los 2000 caracteres.';
      return;
    }

    this.followUpSaving = true;
    this.followUpError = '';
    this.followUpSuccess = '';

    this.api.saveFollowUpPlan(this.appointmentId(), {
      content,
      nextControlDate: this.followUpNextControlDate || null,
      isVisibleToPatient: this.followUpVisibleToPatient
    })
      .pipe(finalize(() => this.followUpSaving = false))
      .subscribe({
        next: plan => {
          this.followUpPlan = plan;
          this.followUpContent = plan.content;
          this.followUpNextControlDate = plan.nextControlDate ?? '';
          this.followUpVisibleToPatient = plan.isVisibleToPatient;
          this.followUpSuccess = plan.isVisibleToPatient
            ? 'Plan guardado y habilitado para el paciente.'
            : 'Plan guardado. El paciente todavía no puede visualizarlo.';
        },
        error: err => {
          this.followUpError = err?.error?.message ??
            'No se pudo guardar el plan de seguimiento.';
        }
      });
  }
}
