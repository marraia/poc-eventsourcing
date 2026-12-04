import type { PaymentHistory } from '../../api/types'
import { ChangeBadge, SourceBadge } from '../../components/ChangeBadge'
import { ChangeList } from '../../components/ChangeList'
import { formatDateTime } from '../../lib/format'

/** GET /payments/{id}/history — cada versão com o diff em relação à anterior. */
export function HistoryTab({ history }: { history: PaymentHistory }) {
  return (
    <>
      <p className="tab-hint">
        Cada linha é um evento do stream. O diff é calculado reproduzindo os eventos e comparando a
        versão <i>N-1</i> com a <i>N</i>.
      </p>
      <ol className="timeline">
        {[...history.entries].reverse().map((e) => (
          <li key={e.version} className={`timeline-item t-${e.changeType.toLowerCase()}`}>
            <div className="timeline-head">
              <span className="version">v{e.version}</span>
              <ChangeBadge type={e.changeType} />
              <SourceBadge source={e.source} />
              <span className="muted small">
                por <b>{e.performedBy}</b> · {formatDateTime(e.occurredAt)}
              </span>
            </div>
            {e.reason && <div className="reason">Motivo: <b>{e.reason}</b></div>}
            <ChangeList changes={e.changes} />
          </li>
        ))}
      </ol>
    </>
  )
}
