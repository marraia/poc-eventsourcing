import { useState } from 'react'
import { useSession } from '../../app/session'
import { useToast } from '../../app/toasts'
import { Empty, ErrorBox, Loading } from '../../components/Feedback'
import { useAsync } from '../../lib/useAsync'
import { LegacyCustomerActions } from '../legacy/LegacyActions'
import { runDemoScenario } from './demoScenario'
import { PaymentDetail } from './PaymentDetail'
import { PaymentFormDialog } from './PaymentFormDialog'
import { PaymentList } from './PaymentList'

interface Props {
  selectedId?: string
  onSelect: (paymentId: string | undefined, ofCustomer?: string) => void
}

export function PaymentsPage({ selectedId, onSelect }: Props) {
  const { api, customerId, setCustomerId, dataVersion, notifyDataChanged } = useSession()
  const notify = useToast()
  const [includeDeleted, setIncludeDeleted] = useState(true)
  const [creating, setCreating] = useState(false)
  const [scenarioStep, setScenarioStep] = useState<string | null>(null)

  const payments = useAsync(() => api.list(customerId, includeDeleted), [api, customerId, includeDeleted, dataVersion])

  async function createScenario() {
    const newCustomer = crypto.randomUUID()
    try {
      const highlighted = await runDemoScenario(newCustomer, setScenarioStep)
      setCustomerId(newCustomer)
      onSelect(highlighted, newCustomer)
      notifyDataChanged()
      notify('success', 'Cenário criado em um cliente novo', '4 pagamentos, 3 alterações, 2 exclusões e 1 restauração.')
    } catch (err) {
      notify('error', 'Falha ao criar o cenário', (err as Error).message)
    } finally {
      setScenarioStep(null)
    }
  }

  return (
    <div className="split">
      <aside className="panel list-panel">
        <div className="panel-toolbar">
          <h2>Pagamentos</h2>
          <button className="button primary small" onClick={() => setCreating(true)}>+ Novo</button>
        </div>
        <label className="toggle">
          <input type="checkbox" checked={includeDeleted} onChange={(e) => setIncludeDeleted(e.target.checked)} />
          Mostrar excluídos
        </label>

        {payments.error && <ErrorBox error={payments.error} action={<button className="button small" onClick={payments.reload}>Tentar de novo</button>} />}
        {!payments.data && !payments.error && <Loading />}
        {payments.data?.length === 0 && (
          <Empty title="Nenhum pagamento para este cliente">
            <p>Inclua um pagamento ou gere um cenário de exemplo com várias alterações e exclusões.</p>
          </Empty>
        )}
        {payments.data && payments.data.length > 0 && (
          <PaymentList payments={payments.data} selectedId={selectedId} onSelect={onSelect} />
        )}

        <LegacyCustomerActions />

        <div className="scenario">
          <button className="button ghost small" disabled={scenarioStep !== null} onClick={createScenario}>
            {scenarioStep ?? 'Gerar cenário de exemplo'}
          </button>
        </div>
      </aside>

      <main className="panel detail-panel">
        {selectedId
          ? <PaymentDetail key={selectedId} paymentId={selectedId} />
          : <Empty title="Selecione um pagamento">
              <p>Veja o histórico de eventos, volte no tempo, compare versões e inspecione o que está gravado no event store.</p>
            </Empty>}
      </main>

      {creating && (
        <PaymentFormDialog onClose={() => setCreating(false)} onSaved={(id) => { setCreating(false); onSelect(id) }} />
      )}
    </div>
  )
}
