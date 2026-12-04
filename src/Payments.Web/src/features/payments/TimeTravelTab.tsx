import { useEffect, useState } from 'react'
import type { PaymentHistory } from '../../api/types'
import { useSession } from '../../app/session'
import { ChangeBadge, StatusBadge } from '../../components/ChangeBadge'
import { ErrorBox } from '../../components/Feedback'
import { formatDate, formatDateTime, formatMoney, METHOD_LABELS } from '../../lib/format'
import { useAsync } from '../../lib/useAsync'

/** GET /payments/{id}?version=N — o estado exato do pagamento em qualquer ponto do passado. */
export function TimeTravelTab({ history }: { history: PaymentHistory }) {
  const { api } = useSession()
  const [version, setVersion] = useState(history.currentVersion)

  useEffect(() => setVersion(history.currentVersion), [history.paymentId, history.currentVersion])

  const state = useAsync(() => api.get(history.paymentId, version), [api, history.paymentId, version])
  const entry = history.entries.find((e) => e.version === version)
  const p = state.data

  return (
    <>
      <p className="tab-hint">
        Arraste para voltar no tempo. O estado é reconstruído aplicando os eventos de 1 até a versão escolhida.
      </p>
      <div className="slider-row">
        <span className="muted small">v1</span>
        <input type="range" min={1} max={history.currentVersion} value={version}
          onChange={(e) => setVersion(Number(e.target.value))} aria-label="Versão" />
        <span className="muted small">v{history.currentVersion}</span>
      </div>

      {entry && (
        <div className="travel-caption">
          <span className="version">Versão {version}</span>
          <ChangeBadge type={entry.changeType} />
          <span className="muted small">por <b>{entry.performedBy}</b> · {formatDateTime(entry.occurredAt)}</span>
          {version === history.currentVersion && <span className="badge badge-current">atual</span>}
        </div>
      )}

      {state.error && <ErrorBox error={state.error} />}
      {p && (
        <dl className={`state-card ${state.loading ? 'is-loading' : ''}`}>
          <div><dt>Valor</dt><dd>{formatMoney(p.amount, p.currency)}</dd></div>
          <div><dt>Data</dt><dd>{formatDate(p.paymentDate)}</dd></div>
          <div><dt>Método</dt><dd>{METHOD_LABELS[p.method]}</dd></div>
          <div><dt>Situação</dt><dd><StatusBadge deleted={p.isDeleted} /></dd></div>
          <div className="span-2"><dt>Descrição</dt><dd>{p.description ?? '—'}</dd></div>
        </dl>
      )}
    </>
  )
}
