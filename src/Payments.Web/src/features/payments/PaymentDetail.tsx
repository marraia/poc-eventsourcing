import { useState } from 'react'
import type { Payment } from '../../api/types'
import { useSession } from '../../app/session'
import { StatusBadge } from '../../components/ChangeBadge'
import { ErrorBox, Loading } from '../../components/Feedback'
import { formatDate, formatMoney, METHOD_LABELS, shortId } from '../../lib/format'
import { LegacyPaymentActions } from '../legacy/LegacyActions'
import { useAsync } from '../../lib/useAsync'
import { CompareTab } from './CompareTab'
import { HistoryTab } from './HistoryTab'
import { PaymentFormDialog } from './PaymentFormDialog'
import { RawEventsTab } from './RawEventsTab'
import { ReasonDialog } from './ReasonDialog'
import { TimeTravelTab } from './TimeTravelTab'

const TABS = [
  { id: 'history', label: 'Histórico' },
  { id: 'travel', label: 'Viagem no tempo' },
  { id: 'compare', label: 'Comparar versões' },
  { id: 'events', label: 'Eventos brutos' },
] as const
type TabId = (typeof TABS)[number]['id']

type Dialog = { kind: 'edit' } | { kind: 'delete' } | { kind: 'restore' } | null

export function PaymentDetail({ paymentId }: { paymentId: string }) {
  const { api, dataVersion } = useSession()
  const [tab, setTab] = useState<TabId>('history')
  const [dialog, setDialog] = useState<Dialog>(null)

  const current = useAsync(() => api.get(paymentId), [api, paymentId, dataVersion])
  const history = useAsync(() => api.history(paymentId), [api, paymentId, dataVersion])

  if (current.error) return <ErrorBox error={current.error} />
  if (!current.data || !history.data) return <Loading />

  const p: Payment = current.data

  return (
    <section className="detail">
      <header className="detail-header">
        <div>
          <div className="detail-title">
            <h2>{p.description ?? 'Sem descrição'}</h2>
            <StatusBadge deleted={p.isDeleted} />
          </div>
          <div className="detail-sub">
            <span className="amount-lg">{formatMoney(p.amount, p.currency)}</span>
            <span>{formatDate(p.paymentDate)} · {METHOD_LABELS[p.method]}</span>
            <span className="muted" title={p.paymentId}>#{shortId(p.paymentId)} · versão {p.version}</span>
          </div>
        </div>
        <div className="detail-actions">
          {p.isDeleted ? (
            <button className="button primary" onClick={() => setDialog({ kind: 'restore' })}>Restaurar</button>
          ) : (
            <>
              <button className="button secondary" onClick={() => setDialog({ kind: 'edit' })}>Alterar</button>
              <button className="button danger-outline" onClick={() => setDialog({ kind: 'delete' })}>Excluir</button>
            </>
          )}
        </div>
      </header>

      {!p.isDeleted && <LegacyPaymentActions payment={p} />}

      <nav className="tabs" role="tablist">
        {TABS.map((t) => (
          <button key={t.id} role="tab" aria-selected={tab === t.id}
            className={`tab ${tab === t.id ? 'active' : ''}`} onClick={() => setTab(t.id)}>
            {t.label}
          </button>
        ))}
      </nav>

      <div className="tab-panel">
        {tab === 'history' && <HistoryTab history={history.data} />}
        {tab === 'travel' && <TimeTravelTab history={history.data} />}
        {tab === 'compare' && <CompareTab history={history.data} />}
        {tab === 'events' && <RawEventsTab paymentId={paymentId} version={p.version} />}
      </div>

      {dialog?.kind === 'edit' && (
        <PaymentFormDialog payment={p} onClose={() => setDialog(null)} onSaved={() => setDialog(null)} />
      )}
      {(dialog?.kind === 'delete' || dialog?.kind === 'restore') && (
        <ReasonDialog action={dialog.kind} payment={p} onClose={() => setDialog(null)} />
      )}
    </section>
  )
}
