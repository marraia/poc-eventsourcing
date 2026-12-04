import type { ChangeType, EventSource } from '../api/types'
import { CHANGE_LABELS, SOURCE_LABELS } from '../lib/format'

export function ChangeBadge({ type }: { type: ChangeType }) {
  return <span className={`badge badge-${type.toLowerCase()}`}>{CHANGE_LABELS[type]}</span>
}

export function StatusBadge({ deleted }: { deleted: boolean }) {
  return deleted
    ? <span className="badge badge-deleted">Excluído</span>
    : <span className="badge badge-active">Ativo</span>
}

/** Destaca eventos que não vieram da API: carga inicial ou alteração direta na tabela (legado). */
export function SourceBadge({ source }: { source: EventSource }) {
  if (source === 'api') return null
  const title = source === 'legacy'
    ? 'Detectado pela reconciliação: alguém gravou direto na tabela payments, sem passar pela API'
    : 'O pagamento já existia na tabela payments antes do event store'
  return <span className={`badge badge-source-${source}`} title={title}>{SOURCE_LABELS[source]}</span>
}
