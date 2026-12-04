import { useState, type FormEvent } from 'react'
import { ApiError } from '../../api/client'
import { createPaymentsApi } from '../../api/paymentsApi'
import { PAYMENT_METHODS, type Payment, type PaymentInput, type PaymentMethod } from '../../api/types'
import { useSession } from '../../app/session'
import { useToast } from '../../app/toasts'
import { Modal } from '../../components/Modal'
import { METHOD_LABELS, todayIso } from '../../lib/format'

interface Props {
  /** Ausente = inclusão; presente = alteração do pagamento nesta versão. */
  payment?: Payment
  onClose: () => void
  onSaved: (paymentId: string) => void
}

const CONCURRENT_USER = 'outro-usuario'

function toForm(p?: Payment) {
  return {
    amount: p ? String(p.amount) : '',
    currency: p?.currency ?? 'BRL',
    paymentDate: p?.paymentDate ?? todayIso(),
    method: p?.method ?? ('Pix' as PaymentMethod),
    description: p?.description ?? '',
  }
}

export function PaymentFormDialog({ payment, onClose, onSaved }: Props) {
  const { api, customerId, userId, notifyDataChanged } = useSession()
  const notify = useToast()
  const isEdit = payment !== undefined

  const [form, setForm] = useState(() => toForm(payment))
  const [reason, setReason] = useState('')
  // Versão que o usuário "está vendo". Vai como expectedVersion: se alguém alterar antes, a API devolve 409.
  const [baseVersion, setBaseVersion] = useState(payment?.version ?? 0)
  const [error, setError] = useState<ApiError | Error | null>(null)
  const [saving, setSaving] = useState(false)

  const set = <K extends keyof typeof form>(key: K, value: (typeof form)[K]) => setForm((f) => ({ ...f, [key]: value }))

  const input = (): PaymentInput => ({
    amount: Number(form.amount.replace(',', '.')),
    currency: form.currency,
    paymentDate: form.paymentDate,
    method: form.method,
    description: form.description.trim() || null,
  })

  async function submit(e: FormEvent) {
    e.preventDefault()
    setSaving(true)
    setError(null)
    try {
      const result = isEdit
        ? await api.amend(payment.paymentId, { ...input(), reason: reason.trim() || null, expectedVersion: baseVersion })
        : await api.register(customerId, input())
      notify('success', isEdit ? `Alterado → versão ${result.version}` : 'Pagamento incluído',
        isEdit ? 'Evento PaymentAmended gravado.' : 'Evento PaymentRegistered gravado.')
      notifyDataChanged()
      onSaved(result.paymentId)
    } catch (err) {
      setError(err as Error)
    } finally {
      setSaving(false)
    }
  }

  /** Recarrega a versão mais recente (após um 409) mantendo o motivo digitado. */
  async function reloadLatest() {
    if (!payment) return
    const latest = await api.get(payment.paymentId)
    setForm(toForm(latest))
    setBaseVersion(latest.version)
    setError(null)
    notify('info', `Dados recarregados (versão ${latest.version})`, 'Refaça sua alteração sobre os dados atuais.')
  }

  /** Emula outra pessoa alterando o mesmo pagamento enquanto este formulário está aberto. */
  async function simulateConcurrentChange() {
    if (!payment) return
    try {
      const other = createPaymentsApi(CONCURRENT_USER)
      const latest = await other.get(payment.paymentId)
      const result = await other.amend(payment.paymentId, {
        amount: latest.amount,
        currency: latest.currency,
        paymentDate: latest.paymentDate,
        method: latest.method,
        description: `${latest.description ?? ''} (ajustado por ${CONCURRENT_USER})`.trim(),
        reason: 'Alteração concorrente simulada',
        expectedVersion: null,
      })
      notifyDataChanged()
      notify('info', `"${CONCURRENT_USER}" gravou a versão ${result.version}`,
        `Seu formulário ainda está na versão ${baseVersion}. Tente salvar para ver o 409.`)
    } catch (err) {
      notify('error', 'Não foi possível simular', (err as Error).message)
    }
  }

  const conflict = error instanceof ApiError && error.isConflict

  return (
    <Modal
      title={isEdit ? 'Alterar pagamento' : 'Novo pagamento'}
      subtitle={isEdit
        ? <>Editando a partir da <b>versão {baseVersion}</b> como <b>{userId}</b></>
        : <>Será gravado como <b>{userId}</b> para o cliente atual</>}
      onClose={onClose}
      footer={
        <>
          {isEdit && (
            <button type="button" className="button ghost" onClick={simulateConcurrentChange}
              title="Outro usuário altera este pagamento agora, para você ver o controle de concorrência">
              Simular alteração concorrente
            </button>
          )}
          <span className="spacer" />
          <button type="button" className="button secondary" onClick={onClose}>Cancelar</button>
          <button type="submit" form="payment-form" className="button primary" disabled={saving}>
            {saving ? 'Salvando…' : isEdit ? 'Salvar alteração' : 'Incluir'}
          </button>
        </>
      }
    >
      <form id="payment-form" className="form-grid" onSubmit={submit}>
        <label>
          Valor
          <input required inputMode="decimal" value={form.amount} placeholder="1500.00"
            onChange={(e) => set('amount', e.target.value)} />
        </label>
        <label>
          Moeda
          <input required maxLength={3} value={form.currency} onChange={(e) => set('currency', e.target.value.toUpperCase())} />
        </label>
        <label>
          Data do pagamento
          <input required type="date" value={form.paymentDate} onChange={(e) => set('paymentDate', e.target.value)} />
        </label>
        <label>
          Método
          <select value={form.method} onChange={(e) => set('method', e.target.value as PaymentMethod)}>
            {PAYMENT_METHODS.map((m) => <option key={m} value={m}>{METHOD_LABELS[m]}</option>)}
          </select>
        </label>
        <label className="span-2">
          Descrição
          <input maxLength={250} value={form.description} onChange={(e) => set('description', e.target.value)} />
        </label>
        {isEdit && (
          <label className="span-2">
            Motivo da alteração <span className="muted">(fica gravado no evento)</span>
            <input value={reason} placeholder="Ex.: valor digitado errado" onChange={(e) => setReason(e.target.value)} />
          </label>
        )}
      </form>

      {error && (
        <div className={`error-box ${conflict ? 'conflict' : ''}`} role="alert">
          <strong>{error instanceof ApiError ? `${error.status} · ${error.title}` : 'Erro'}</strong>
          <div>{error.message}</div>
          {conflict && (
            <button type="button" className="button small" onClick={reloadLatest}>Recarregar a versão atual</button>
          )}
        </div>
      )}
    </Modal>
  )
}
