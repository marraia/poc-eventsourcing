import type { ChangeType } from '../api/types'
import { CHANGE_LABELS } from '../lib/format'

export function ChangeBadge({ type }: { type: ChangeType }) {
  return <span className={`badge badge-${type.toLowerCase()}`}>{CHANGE_LABELS[type]}</span>
}

export function StatusBadge({ deleted }: { deleted: boolean }) {
  return deleted
    ? <span className="badge badge-deleted">Excluído</span>
    : <span className="badge badge-active">Ativo</span>
}
