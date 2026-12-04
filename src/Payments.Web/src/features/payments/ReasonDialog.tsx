import { useState, type FormEvent } from 'react'
import type { Payment } from '../../api/types'
import { useSession } from '../../app/session'
import { useToast } from '../../app/toasts'
import { Modal } from '../../components/Modal'
import { formatMoney } from '../../lib/format'

interface Props {
  action: 'delete' | 'restore'
  payment: Payment
  onClose: () => void
}

/** Excluir (motivo obrigatório) ou restaurar (motivo opcional). A tabela muda; o histórico nunca é apagado. */
export function ReasonDialog({ action, payment, onClose }: Props) {
  const { api, userId, notifyDataChanged } = useSession()
  const notify = useToast()
  const [reason, setReason] = useState('')
  const [error, setError] = useState<Error | null>(null)
  const isDelete = action === 'delete'

  async function submit(e: FormEvent) {
    e.preventDefault()
    try {
      const result = isDelete
        ? await api.remove(payment.paymentId, reason, payment.version)
        : await api.restore(payment.paymentId, reason || null, payment.version)
      notify('success', `${isDelete ? 'Excluído' : 'Restaurado'} → versão ${result.version}`,
        `Evento ${isDelete ? 'PaymentDeleted' : 'PaymentRestored'} gravado. O histórico continua completo.`)
      notifyDataChanged()
      onClose()
    } catch (err) {
      setError(err as Error)
    }
  }

  return (
    <Modal
      title={isDelete ? 'Excluir pagamento' : 'Restaurar pagamento'}
      subtitle={<>{payment.description ?? 'Sem descrição'} · {formatMoney(payment.amount, payment.currency)} · como <b>{userId}</b></>}
      onClose={onClose}
      footer={
        <>
          <span className="spacer" />
          <button type="button" className="button secondary" onClick={onClose}>Cancelar</button>
          <button type="submit" form="reason-form" className={`button ${isDelete ? 'danger' : 'primary'}`}>
            {isDelete ? 'Excluir' : 'Restaurar'}
          </button>
        </>
      }
    >
      <form id="reason-form" onSubmit={submit} className="stack">
        {isDelete && (
          <p className="muted small">
            Na mesma transação: grava o evento <code>PaymentDeleted</code> (com a linha completa) e faz o
            <code>DELETE</code> físico na tabela <code>payments</code>. Os processos que leem a tabela deixam de ver
            o pagamento na hora; o histórico continua no event store e ele pode ser restaurado.
          </p>
        )}
        <label>
          Motivo {isDelete ? '' : <span className="muted">(opcional)</span>}
          <input autoFocus required={isDelete} value={reason} onChange={(e) => setReason(e.target.value)}
            placeholder={isDelete ? 'Ex.: lançado em duplicidade' : 'Ex.: excluído por engano'} />
        </label>
        {error && <div className="error-box" role="alert">{error.message}</div>}
      </form>
    </Modal>
  )
}
