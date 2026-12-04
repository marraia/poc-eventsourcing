// Contratos da API (espelham os DTOs da camada Application).

export const PAYMENT_METHODS = ['Pix', 'CreditCard', 'DebitCard', 'BankSlip', 'BankTransfer', 'Cash'] as const
export type PaymentMethod = (typeof PAYMENT_METHODS)[number]

export const CHANGE_TYPES = ['Registered', 'Amended', 'Deleted', 'Restored'] as const
export type ChangeType = (typeof CHANGE_TYPES)[number]

export interface Payment {
  paymentId: string
  customerId: string
  version: number
  amount: number
  currency: string
  paymentDate: string // yyyy-MM-dd
  method: PaymentMethod
  description: string | null
  isDeleted: boolean
}

export interface PaymentInput {
  amount: number
  currency: string
  paymentDate: string
  method: PaymentMethod
  description: string | null
}

export interface AmendInput extends PaymentInput {
  reason: string | null
  expectedVersion: number | null
}

export interface CommandResult {
  paymentId: string
  version: number
}

export interface FieldChange {
  field: string
  from: unknown
  to: unknown
}

export interface HistoryEntry {
  paymentId: string
  version: number
  changeType: ChangeType
  occurredAt: string
  performedBy: string
  reason: string | null
  changes: FieldChange[]
}

export interface PaymentHistory {
  paymentId: string
  customerId: string
  currentVersion: number
  isDeleted: boolean
  entries: HistoryEntry[]
}

export interface PaymentComparison {
  paymentId: string
  fromVersion: number
  toVersion: number
  from: Payment
  to: Payment
  changes: FieldChange[]
}

export interface AuditSummary {
  paymentsAffected: number
  registered: number
  amended: number
  deleted: number
  restored: number
}

export interface AuditTrail {
  customerId: string
  from: string | null
  to: string | null
  summary: AuditSummary
  entries: HistoryEntry[]
}

export interface AuditFilters {
  from?: string
  to?: string
  changeType?: ChangeType
}

export interface RawEvent {
  eventId: string
  streamId: string
  version: number
  eventType: string
  data: Record<string, unknown>
  metadata: { occurredAt: string; performedBy: string; correlationId: string }
}
