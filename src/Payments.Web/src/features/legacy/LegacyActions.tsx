import { useState } from 'react'
import type { Payment } from '../../api/types'
import { useSession } from '../../app/session'
import { useToast } from '../../app/toasts'
import { formatMoney } from '../../lib/format'

/**
 * DEMO: simula um processo legado gravando direto na tabela payments (sem API, sem evento).
 * A tabela muda na hora; o histórico só registra quando a reconciliação roda (a cada ~10s, ou "Reconciliar agora").
 */
export function LegacyPaymentActions({ payment }: { payment: Payment }) {
  const { api, notifyDataChanged } = useSession()
  const notify = useToast()
  const [busy, setBusy] = useState(false)

  async function run(action: () => Promise<unknown>, title: string) {
    setBusy(true)
    try {
      await action()
      notifyDataChanged()
      notify('success', title,
        'Gravado direto na tabela payments, sem evento. A tabela já mostra o novo dado; o histórico registra na próxima reconciliação.')
    } catch (err) {
      notify('error', 'Falha na simulação', (err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  const newAmount = Math.round(payment.amount * 1.1 * 100) / 100

  return (
    <div className="legacy-box">
      <h3>Simular processo legado</h3>
      <p>SQL direto na tabela <code>payments</code>, como um sistema antigo faria — sem passar pela API.</p>
      <div className="actions">
        <button className="button secondary small" disabled={busy}
          onClick={() => run(() => api.legacy.updateAmount(payment.paymentId, newAmount), `UPDATE: valor → ${formatMoney(newAmount, payment.currency)}`)}>
          UPDATE valor (+10%)
        </button>
        <button className="button danger-outline small" disabled={busy}
          onClick={() => run(() => api.legacy.remove(payment.paymentId), 'DELETE direto na tabela')}>
          DELETE direto
        </button>
        <ReconcileButton />
      </div>
    </div>
  )
}

export function LegacyCustomerActions() {
  const { api, customerId, notifyDataChanged } = useSession()
  const notify = useToast()
  const [busy, setBusy] = useState(false)

  async function insert() {
    setBusy(true)
    try {
      await api.legacy.insert(customerId, 321.45, 'Lançado pelo sistema legado')
      notifyDataChanged()
      notify('success', 'INSERT direto na tabela', 'A linha já aparece na lista (versão 0 = ainda sem histórico) até a reconciliação registrar.')
    } catch (err) {
      notify('error', 'Falha na simulação', (err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="legacy-box">
      <h3>Processo legado (demo)</h3>
      <p>Grava direto na tabela <code>payments</code>. A reconciliação transforma em evento “fora do sistema”.</p>
      <div className="actions">
        <button className="button secondary small" disabled={busy} onClick={insert}>INSERT direto</button>
        <ReconcileButton />
      </div>
    </div>
  )
}

function ReconcileButton() {
  const { api, notifyDataChanged } = useSession()
  const notify = useToast()
  const [busy, setBusy] = useState(false)

  async function reconcile() {
    setBusy(true)
    try {
      const result = await api.reconcile()
      notifyDataChanged()
      notify('success', `Reconciliação: ${result.recorded} evento(s) registrado(s)`,
        result.recorded > 0
          ? 'As mudanças feitas direto na tabela agora estão no histórico, marcadas como “fora do sistema”.'
          : 'Nenhuma divergência entre a tabela payments e o event store.')
    } catch (err) {
      notify('error', 'Falha na reconciliação', (err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return <button className="button ghost small" disabled={busy} onClick={reconcile}>Reconciliar agora</button>
}
