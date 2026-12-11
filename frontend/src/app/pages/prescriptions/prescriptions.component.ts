import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { CommonModule, Location } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize, forkJoin } from 'rxjs';
import { ApiService } from '../../core/api.service';
import {
  PatientIndication,
  Prescription,
  PrescriptionItem,
  PrescriptionDraft
} from '../../models/models';
import { AlertModalComponent } from '../../shared/alert-modal/alert-modal.component';
import { PrescriptionReviewComponent } from '../../shared/prescription-review/prescription-review.component';
import { AuthService } from '../../core/auth.service';
import { ListPagerComponent } from '../../shared/list-pager/list-pager.component';

@Component({
  selector: 'app-prescriptions',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    AlertModalComponent,
    PrescriptionReviewComponent,
    ListPagerComponent
  ],
  templateUrl: './prescriptions.component.html',
  styleUrl: './prescriptions.component.css'
})
export class PrescriptionsComponent implements OnInit {
  private readonly api = inject(ApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly destroyRef = inject(DestroyRef);

  readonly auth = inject(AuthService);
  readonly appointmentId = this.route.snapshot.paramMap.get('appointmentId');

  prescriptions: Prescription[] = [];
  indications: PatientIndication[] = [];

  selected?: Prescription;
  selectedIndication?: PatientIndication;

  showIndicationsTab = false;
  creating = false;
  canIssue = false;
  loading = false;
  busy = false;
  detailLoading = false;

  patientName = '';
  patientDni = '';
  professionalName = '';

  pendingIssue?: PrescriptionDraft;
  generalIndications = '';
  items: PrescriptionItem[] = [];

  alertMessage = '';
  success = '';

  search = '';
  from = '';
  to = '';

  // Parámetros para regresar a la pantalla de origen.
  fromSource: string | null = null;
  returnTab: string | null = null;

  prescriptionPage = 1;
  indicationPage = 1;

  readonly pageSize = 8;

  get dateError(): string {
    return this.from && this.to && this.from > this.to
      ? 'La fecha Desde no puede ser posterior a Hasta.'
      : '';
  }

  filterChanged(): void {
    this.prescriptionPage = 1;
    this.indicationPage = 1;
  }

  private matches(date: string, professional: string): boolean {
    const parts = new Intl.DateTimeFormat('en-US', {
      timeZone: 'America/Lima',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit'
    }).formatToParts(new Date(date));

    const part = (type: string) =>
      parts.find(x => x.type === type)?.value ?? '';

    const day = `${part('year')}-${part('month')}-${part('day')}`;

    return (!this.search.trim() ||
      professional.toLocaleLowerCase('es-PE')
        .includes(this.search.trim().toLocaleLowerCase('es-PE')))
      && (!this.from || day >= this.from)
      && (!this.to || day <= this.to);
  }

  get filteredPrescriptions(): Prescription[] {
    return this.dateError
      ? []
      : this.prescriptions.filter(x =>
          this.matches(x.issuedAt, x.professional)
        );
  }

  get visiblePrescriptions(): Prescription[] {
    return this.filteredPrescriptions.slice(
      (this.prescriptionPage - 1) * this.pageSize,
      this.prescriptionPage * this.pageSize
    );
  }

  get filteredIndications(): PatientIndication[] {
    return this.dateError
      ? []
      : this.indications.filter(x =>
          this.matches(x.attentionDate, x.professional)
        );
  }

  get visibleIndications(): PatientIndication[] {
    return this.filteredIndications.slice(
      (this.indicationPage - 1) * this.pageSize,
      this.indicationPage * this.pageSize
    );
  }

  ngOnInit(): void {
    // Recuperar el origen y la pestaña desde los queryParams.
    this.route.queryParamMap
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(params => {
        this.fromSource = params.get('from');
        this.returnTab = params.get('tab');
      });

    this.load();
  }

  // Regresar a la pantalla desde donde se abrió Recetas.
  goBack(): void {
    if (this.fromSource === 'agenda') {
      this.router.navigate(['/app/agenda'], {
        queryParams: this.returnTab
          ? { tab: this.returnTab }
          : {}
      });
    } else if (this.fromSource === 'appointments') {
      this.router.navigate(['/app/mis-citas']);
    } else if (window.history.length > 1) {
      this.location.back();
    } else {
      this.router.navigate(['/app/agenda']);
    }
  }

  load(): void {
    this.loading = true;
    this.selected = undefined;
    this.selectedIndication = undefined;
    this.creating = false;

    if (this.appointmentId) {
      forkJoin({
        prescriptions: this.api.appointmentPrescriptions(this.appointmentId),
        appointment: this.api.professionalAppointmentDetail(this.appointmentId)
      })
        .pipe(
          takeUntilDestroyed(this.destroyRef),
          finalize(() => this.loading = false)
        )
        .subscribe({
          next: data => {
            this.prescriptions = data.prescriptions;
            this.patientName = data.appointment.patient.fullName;
            this.patientDni = data.appointment.patient.dni;
            this.professionalName =
              data.appointment.professional ||
              this.auth.user()?.fullName ||
              '';
            this.canIssue = data.appointment.status === 'Atendida';
          },
          error: error => this.showError(error)
        });
    } else {
      forkJoin({
        prescriptions: this.api.myPrescriptions(),
        indications: this.api.myIndications()
      })
        .pipe(
          takeUntilDestroyed(this.destroyRef),
          finalize(() => this.loading = false)
        )
        .subscribe({
          next: data => {
            this.prescriptions = data.prescriptions;
            this.indications = data.indications;
          },
          error: error => this.showError(error)
        });
    }
  }

  open(id: string): void {
    if (this.busy || this.detailLoading) return;

    this.selected = undefined;
    this.selectedIndication = undefined;
    this.creating = false;
    this.detailLoading = true;

    this.api.prescription(id)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.detailLoading = false)
      )
      .subscribe({
        next: value => this.selected = value,
        error: error => this.showError(error)
      });
  }

  openIndication(id: string): void {
    if (this.busy || this.detailLoading) return;

    this.selected = undefined;
    this.selectedIndication = undefined;
    this.creating = false;
    this.detailLoading = true;

    this.api.indication(id)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.detailLoading = false)
      )
      .subscribe({
        next: value => this.selectedIndication = value,
        error: error => this.showError(error)
      });
  }

  startNew(): void {
    if (!this.canIssue || this.busy) return;

    this.creating = true;
    this.selected = undefined;
    this.selectedIndication = undefined;
    this.items = [];
    this.generalIndications = '';
    this.success = '';
  }

  addItem(): void {
    if (!this.busy && this.items.length < 20) {
      this.items.push({
        medication: '',
        dose: '',
        frequency: '',
        duration: '',
        instructions: ''
      });
    }
  }

  issue(): void {
    if (
      this.busy ||
      this.pendingIssue ||
      !this.appointmentId ||
      !this.canIssue
    ) return;

    if (!this.items.length && !this.generalIndications.trim()) {
      this.alertMessage =
        'Registra al menos un medicamento o indicaciones generales.';
      return;
    }

    if (this.items.some(x => !x.medication.trim())) return;

    // Confirmar exactamente la copia que se muestra en el resumen.
    this.pendingIssue = {
      generalIndications: this.generalIndications.trim() || null,
      items: this.items.map(x => ({
        medication: x.medication.trim(),
        dose: x.dose?.trim() || null,
        frequency: x.frequency?.trim() || null,
        duration: x.duration?.trim() || null,
        instructions: x.instructions?.trim() || null
      }))
    };
  }

  confirmIssue(): void {
    if (
      this.busy ||
      !this.pendingIssue ||
      !this.appointmentId ||
      !this.canIssue
    ) return;

    const payload = this.pendingIssue;

    this.busy = true;
    this.success = '';

    this.api.issuePrescription(this.appointmentId, payload)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.busy = false)
      )
      .subscribe({
        next: value => {
          this.pendingIssue = undefined;
          this.prescriptions = [value, ...this.prescriptions];
          this.selected = value;
          this.creating = false;
          this.success = 'Receta emitida y disponible para el paciente.';
        },
        error: error => {
          this.pendingIssue = undefined;
          this.showError(error);
        }
      });
  }

  deactivate(value: Prescription): void {
    if (
      !value.canDeactivate ||
      this.busy ||
      !window.confirm('¿Deseas anular esta receta? El paciente dejará de verla.')
    ) return;

    this.busy = true;
    this.success = '';

    this.api.deactivatePrescription(value.id)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.busy = false)
      )
      .subscribe({
        next: updated => {
          this.selected = updated;
          this.prescriptions = this.prescriptions.map(
            x => x.id === updated.id ? updated : x
          );
          this.success =
            'Receta anulada. El registro se conserva en el historial del profesional.';
        },
        error: error => this.showError(error)
      });
  }

  closeDrawer(): void {
    if (this.busy) return;

    this.selected = undefined;
    this.selectedIndication = undefined;
    this.creating = false;
  }

  private showError(error: any): void {
    this.alertMessage =
      error?.error?.message ??
      (error?.status === 404
        ? 'Receta o indicación no disponible o sin permiso de acceso.'
        : 'No se pudo completar la operación. Intenta nuevamente.');
  }
}