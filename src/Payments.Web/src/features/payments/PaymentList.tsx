import type { Payment } from '../../api/types'
import { StatusBadge } from '../../components/ChangeBadge'
import { formatDate, formatMoney, METHOD_LABELS } from '../../lib/format'

interface Props {
  payments: Payment[]
  selectedId?: string
  onSelect: (paymentId: string) => void
}

export function PaymentList({ payments, selectedId, onSelect }: Props) {
  return (
    <ul className="payment-list">
      {payments.map((p) => (
        <li key={p.paymentId}>
          <button
            className={`payment-item ${p.paymentId === selectedId ? 'selected' : ''} ${p.isDeleted ? 'is-deleted' : ''}`}
            onClick={() => onSelect(p.paymentId)}
          >
            <div className="payment-item-main">
              <span className="payment-desc">{p.description ?? 'Sem descrição'}</span>
              <span className="payment-amount">{formatMoney(p.amount, p.currency)}</span>
            </div>
            <div className="payment-item-meta">
              <span>{formatDate(p.paymentDate)} · {METHOD_LABELS[p.method]}</span>
              <span className="meta-right">
                <span className="version-pill" title="Quantidade de eventos no stream">v{p.version}</span>
                <StatusBadge deleted={p.isDeleted} />
              </span>
            </div>
          </button>
        </li>
      ))}
    </ul>
  )
}
