import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { PaymentSummary } from '../../models/models';

@Component({
  selector: 'app-paypal-return',
  standalone: true,
  imports: [CommonModule, RouterLink],
  templateUrl: './paypal-return.component.html',
  styleUrl: './paypal-return.component.css'
})
export class PayPalReturnComponent implements OnInit {
  loading = true;
  cancelled = false;
  message = '';
  payment?: PaymentSummary;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly api: ApiService
  ) {}

  ngOnInit(): void {
    const orderId = this.route.snapshot.queryParamMap.get('token') ?? '';
    this.cancelled = this.route.snapshot.queryParamMap.get('cancelled') === 'true';
    if (!orderId) {
      this.loading = false;
      this.message = 'PayPal no devolvió un identificador de operación válido.';
      return;
    }

    const request = this.cancelled
      ? this.api.cancelPayPal(orderId)
      : this.api.capturePayPal(orderId);
    request.subscribe({
      next: payment => {
        this.payment = payment;
        this.loading = false;
      },
      error: error => {
        this.message = error?.error?.message ?? 'No se pudo confirmar el estado del pago con PayPal.';
        this.loading = false;
      }
    });
  }
}
