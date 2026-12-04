import type { FieldChange } from '../api/types'
import { FIELD_LABELS, formatFieldValue } from '../lib/format'

/** Lista "campo: de → para". Na inclusão (from nulo) mostra só o valor inicial. */
export function ChangeList({ changes }: { changes: FieldChange[] }) {
  if (changes.length === 0) return <p className="muted small">Nenhuma diferença.</p>

  return (
    <ul className="change-list">
      {changes.map((c) => (
        <li key={c.field} className="change">
          <span className="change-field">{FIELD_LABELS[c.field] ?? c.field}</span>
          {c.from !== null && c.from !== undefined && (
            <>
              <span className="change-from">{formatFieldValue(c.field, c.from)}</span>
              <span className="change-arrow" aria-label="para">→</span>
            </>
          )}
          <span className="change-to">{formatFieldValue(c.field, c.to)}</span>
        </li>
      ))}
    </ul>
  )
}
