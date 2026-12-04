export type ClaimStatus =
  | 'Submitted'
  | 'UnderReview'
  | 'InformationRequested'
  | 'Approved'
  | 'Rejected'
  | 'Settled';

export interface ClaimNote {
  author: string;
  message: string;
  createdAt: string;
  visibleToClaimant: boolean;
}

export interface ClaimRecord {
  id: string;
  reference: string;
  market: string;
  claimType: string;
  policyNumber: string;
  claimantName: string;
  email: string;
  incidentDate: string;
  description: string;
  estimatedLoss: number;
  reserve: number;
  status: ClaimStatus;
  assignedTo: string | null;
  decisionReason: string | null;
  createdAt: string;
  updatedAt: string;
  documents: string[];
  notes: ClaimNote[];
}

export interface MarketOption {
  code: string;
  name: string;
  currency: string;
}

export interface DashboardSummary {
  totalClaims: number;
  openClaims: number;
  exposureByMarket: { market: string; currency: string; amount: number }[];
  awaitingClaimant: number;
  workload: { staffName: string; openClaims: number }[];
}

export interface ClaimantClaim {
  reference: string;
  id: string;
  market: string;
  claimType: string;
  status: ClaimStatus;
  incidentDate: string;
  updatedAt: string;
  decisionReason: string | null;
  notes: ClaimNote[];
}
