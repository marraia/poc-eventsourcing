import { useMemo, useState } from 'react'
import { CHANGE_TYPES, type AuditFilters, type ChangeType } from '../../api/types'
import { useSession } from '../../app/session'
import { ChangeBadge, SourceBadge } from '../../components/ChangeBadge'
import { ChangeList } from '../../components/ChangeList'
import { Empty, ErrorBox, Loading } from '../../components/Feedback'
import { CHANGE_LABELS, formatDateTime, shortId } from '../../lib/format'
import { useAsync } from '../../lib/useAsync'

/** GET /customers/{id}/payments/audit — tudo o que aconteceu com os pagamentos do cliente. */
export function AuditPage({ onOpenPayment }: { onOpenPayment: (paymentId: string) => void }) {
  const { api, customerId, dataVersion } = useSession()
  const [filters, setFilters] = useState<AuditFilters>({})

  const audit = useAsync(() => api.audit(customerId, filters), [api, customerId, filters, dataVersion])
  // Para rotular cada entrada com a descrição atual do pagamento (inclusive os excluídos).
  const payments = useAsync(() => api.list(customerId, true), [api, customerId, dataVersion])
  const labels = useMemo(
    () => new Map(payments.data?.map((p) => [p.paymentId, p.description ?? 'Sem descrição'])),
    [payments.data],
  )

  const set = (patch: Partial<AuditFilters>) => setFilters((f) => ({ ...f, ...patch }))
  const summary = audit.data?.summary

  return (
    <div className="panel audit">
      <div className="panel-toolbar">
        <div>
          <h2>Trilha de auditoria do cliente</h2>
          <p className="muted small">Todas as inclusões, alterações, exclusões e restaurações, em ordem cronológica, com o diff de cada uma.</p>
        </div>
      </div>

      <div className="filters">
        <label className="inline">De <input type="date" value={filters.from ?? ''} onChange={(e) => set({ from: e.target.value || undefined })} /></label>
        <label className="inline">Até <input type="date" value={filters.to ?? ''} onChange={(e) => set({ to: e.target.value || undefined })} /></label>
        <label className="inline">
          Operação
          <select value={filters.changeType ?? ''} onChange={(e) => set({ changeType: (e.target.value || undefined) as ChangeType | undefined })}>
            <option value="">Todas</option>
            {CHANGE_TYPES.map((t) => <option key={t} value={t}>{CHANGE_LABELS[t]}</option>)}
          </select>
        </label>
        {(filters.from || filters.to || filters.changeType) && (
          <button className="button ghost small" onClick={() => setFilters({})}>Limpar filtros</button>
        )}
      </div>

      {summary && (
        <div className="summary">
          <div className="stat"><span>{summary.paymentsAffected}</span>pagamentos afetados</div>
          <div className="stat s-registered"><span>{summary.registered}</span>inclusões</div>
          <div className="stat s-amended"><span>{summary.amended}</span>alterações</div>
          <div className="stat s-deleted"><span>{summary.deleted}</span>exclusões</div>
          <div className="stat s-restored"><span>{summary.restored}</span>restaurações</div>
          <div className="stat s-legacy" title="Alterações gravadas direto na tabela payments, detectadas pela reconciliação">
            <span>{summary.outsideSystem}</span>fora do sistema
          </div>
        </div>
      )}

      {audit.error && <ErrorBox error={audit.error} />}
      {!audit.data && !audit.error && <Loading />}
      {audit.data?.entries.length === 0 && <Empty title="Nada encontrado com esses filtros" />}

      {audit.data && audit.data.entries.length > 0 && (
        <ol className="timeline audit-timeline">
          {[...audit.data.entries].reverse().map((e) => (
            <li key={`${e.paymentId}-${e.version}`} className={`timeline-item t-${e.changeType.toLowerCase()}`}>
              <div className="timeline-head">
                <ChangeBadge type={e.changeType} />
                <SourceBadge source={e.source} />
                <button className="link" onClick={() => onOpenPayment(e.paymentId)} title="Abrir pagamento">
                  {labels.get(e.paymentId) ?? 'Pagamento'} <span className="muted">#{shortId(e.paymentId)}</span>
                </button>
                <span className="version">v{e.version}</span>
                <span className="muted small">por <b>{e.performedBy}</b> · {formatDateTime(e.occurredAt)}</span>
              </div>
              {e.reason && <div className="reason">Motivo: <b>{e.reason}</b></div>}
              <ChangeList changes={e.changes} />
            </li>
          ))}
        </ol>
      )}
    </div>
  )
}
