import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { CommonModule } from '@angular/common';
import { Component, inject, OnInit } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  ClaimantClaim,
  ClaimRecord,
  ClaimStatus,
  DashboardSummary,
  MarketOption,
} from './claim.models';

type PortalRole = 'claimant' | 'staff';
type ClaimantView = 'report' | 'track';
type StatusFilter = 'All' | ClaimStatus;

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, FormsModule, ReactiveFormsModule],
  templateUrl: './app.component.html',
  styleUrl: './app.component.css',
})
export class AppComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly apiUrl = 'http://localhost:5055/api';

  readonly claimForm = this.fb.nonNullable.group({
    market: ['AU', Validators.required],
    claimType: ['Motor', Validators.required],
    policyNumber: ['', [Validators.required, Validators.maxLength(50)]],
    claimantName: ['', [Validators.required, Validators.maxLength(100)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    incidentDate: [new Date().toISOString().slice(0, 10), Validators.required],
    description: ['', [Validators.required, Validators.maxLength(2000)]],
    estimatedLoss: [0, [Validators.required, Validators.min(0.01), Validators.max(100_000_000)]],
  });

  markets: MarketOption[] = [];
  claims: ClaimRecord[] = [];
  dashboard: DashboardSummary | null = null;
  selectedClaim: ClaimRecord | null = null;
  trackedClaim: ClaimantClaim | null = null;
  role: PortalRole = 'claimant';
  claimantView: ClaimantView = 'report';
  statusFilter: StatusFilter = 'All';
  trackReference = '';
  readonly today = new Date().toISOString().slice(0, 10);
  assignedStaff = 'Jordan Lee';
  reserveInput = 0;
  informationRequest = '';
  decisionReason = '';
  additionalMessage = '';
  documentNames = '';
  error = '';
  notice = '';
  submitting = false;

  readonly filters: StatusFilter[] = [
    'All',
    'Submitted',
    'UnderReview',
    'InformationRequested',
    'Approved',
    'Rejected',
    'Settled',
  ];

  ngOnInit(): void {
    this.loadMarkets();
    this.loadClaims();
    this.loadDashboard();
  }

  setRole(role: PortalRole): void {
    this.role = role;
    this.error = '';
    this.notice = '';
    if (role === 'staff') {
      this.loadClaims();
      this.loadDashboard();
    }
  }

  setClaimantView(view: ClaimantView): void {
    this.claimantView = view;
    this.error = '';
    this.notice = '';
  }

  setFilter(filter: StatusFilter): void {
    this.statusFilter = filter;
    this.loadClaims();
  }

  selectClaim(claim: ClaimRecord): void {
    this.error = '';
    this.http.get<ClaimRecord>(`${this.apiUrl}/claims/${claim.id}`).subscribe({
      next: (detail) => {
        this.selectedClaim = detail;
        this.assignedStaff = detail.assignedTo ?? 'Jordan Lee';
        this.reserveInput = detail.reserve || detail.estimatedLoss;
        this.decisionReason = '';
        this.informationRequest = '';
      },
      error: (error: unknown) => this.showError(error),
    });
  }

  createClaim(): void {
    this.error = '';
    this.notice = '';
    if (this.claimForm.invalid) {
      this.claimForm.markAllAsTouched();
      return;
    }

    this.submitting = true;
    this.http.post<ClaimRecord>(`${this.apiUrl}/claims`, this.claimForm.getRawValue()).subscribe({
      next: (claim) => {
        this.submitting = false;
        this.trackReference = claim.reference;
        this.claimantView = 'track';
        this.trackClaim();
        this.notice = `Your claim was submitted. Save this reference: ${claim.reference}`;
        this.refreshStaffData();
        this.claimForm.reset({
          market: 'AU',
          claimType: 'Motor',
          policyNumber: '',
          claimantName: '',
          email: '',
          incidentDate: new Date().toISOString().slice(0, 10),
          description: '',
          estimatedLoss: 0,
        });
      },
      error: (error: unknown) => {
        this.submitting = false;
        this.showError(error);
      },
    });
  }

  trackClaim(): void {
    const reference = this.trackReference.trim();
    if (!reference) {
      this.error = 'Enter the claim reference from your confirmation.';
      return;
    }

    this.error = '';
    this.notice = '';
    this.trackedClaim = null;
    this.http.get<ClaimantClaim>(`${this.apiUrl}/claims/track/${encodeURIComponent(reference)}`).subscribe({
      next: (claim) => {
        this.trackedClaim = claim;
      },
      error: (error: unknown) => this.showError(error, 'We could not find a claim with that reference.'),
    });
  }

  assignClaim(): void {
    this.updateSelectedClaim('assign', { staffName: this.assignedStaff }, 'Claim assigned.');
  }

  requestMoreInformation(): void {
    if (!this.informationRequest.trim()) {
      this.error = 'Add a message explaining what information is needed.';
      return;
    }
    this.updateSelectedClaim(
      'request-information',
      { message: this.informationRequest.trim() },
      'Information requested from the claimant.',
    );
  }

  decide(decision: 'Approved' | 'Rejected'): void {
    if (!this.decisionReason.trim()) {
      this.error = 'Enter a clear reason before recording a decision.';
      return;
    }
    this.updateSelectedClaim(
      'decision',
      {
        decision,
        reason: this.decisionReason.trim(),
        reserve: decision === 'Approved' ? Number(this.reserveInput) : 0,
      },
      `Claim ${decision.toLowerCase()}.`,
    );
  }

  settleClaim(): void {
    this.updateSelectedClaim('settle', {}, 'Settlement recorded.');
  }

  provideInformation(): void {
    if (!this.trackedClaim || !this.additionalMessage.trim()) {
      this.error = 'Add a message before sending additional information.';
      return;
    }

    const documents = this.documentNames
      .split(',')
      .map((name) => name.trim())
      .filter(Boolean);
    this.error = '';
    this.http.post<ClaimRecord>(
      `${this.apiUrl}/claims/${this.trackedClaim.id}/information`,
      { message: this.additionalMessage.trim(), documents },
    ).subscribe({
      next: () => {
        this.additionalMessage = '';
        this.documentNames = '';
        this.trackClaim();
        this.notice = 'Your additional information was sent to the claims team.';
      },
      error: (error: unknown) => this.showError(error),
    });
  }

  statusLabel(status: ClaimStatus): string {
    return status.replace(/([a-z])([A-Z])/g, '$1 $2');
  }

  currencyFor(market: string): string {
    return this.markets.find((item) => item.code === market)?.currency ?? 'USD';
  }

  private loadMarkets(): void {
    this.http.get<MarketOption[]>(`${this.apiUrl}/markets`).subscribe({
      next: (markets) => {
        this.markets = markets;
      },
      error: (error: unknown) => this.showError(error, 'The market list could not be loaded.'),
    });
  }

  private loadClaims(): void {
    const status = this.statusFilter === 'All' ? '' : `?status=${this.statusFilter}`;
    this.http.get<ClaimRecord[]>(`${this.apiUrl}/claims${status}`).subscribe({
      next: (claims) => {
        this.claims = claims;
        if (this.selectedClaim) {
          const current = claims.find((claim) => claim.id === this.selectedClaim?.id);
          if (current) {
            this.selectedClaim = current;
          }
        }
      },
      error: (error: unknown) => this.showError(error, 'The claims queue could not be loaded.'),
    });
  }

  private loadDashboard(): void {
    this.http.get<DashboardSummary>(`${this.apiUrl}/dashboard`).subscribe({
      next: (dashboard) => {
        this.dashboard = dashboard;
      },
      error: (error: unknown) => this.showError(error, 'The team dashboard could not be loaded.'),
    });
  }

  private refreshStaffData(): void {
    this.loadClaims();
    this.loadDashboard();
  }

  private updateSelectedClaim(endpoint: string, body: object, message: string): void {
    if (!this.selectedClaim) {
      return;
    }
    this.error = '';
    this.notice = '';
    this.http.post<ClaimRecord>(
      `${this.apiUrl}/claims/${this.selectedClaim.id}/${endpoint}`,
      body,
    ).subscribe({
      next: (claim) => {
        this.selectedClaim = claim;
        this.notice = message;
        this.refreshStaffData();
      },
      error: (error: unknown) => this.showError(error),
    });
  }

  private showError(error: unknown, fallback = 'The request could not be completed.'): void {
    if (error instanceof HttpErrorResponse) {
      this.error = error.error?.detail ?? error.error?.error ?? error.error?.title ?? fallback;
      return;
    }
    this.error = fallback;
  }
}
