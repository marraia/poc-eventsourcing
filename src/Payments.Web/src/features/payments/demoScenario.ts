import { createPaymentsApi } from '../../api/paymentsApi'
import type { Payment, PaymentInput } from '../../api/types'

/**
 * Cria uma história realista para um cliente, com usuários diferentes:
 * inclusões, alterações, uma exclusão definitiva e uma exclusão desfeita.
 */
export async function runDemoScenario(customerId: string, onStep?: (text: string) => void) {
  const maria = createPaymentsApi('maria')
  const joao = createPaymentsApi('joao')
  const ana = createPaymentsApi('ana')
  const step = (text: string) => onStep?.(text)

  const register = async (input: PaymentInput) => (await maria.register(customerId, input)).paymentId
  const amend = (api: typeof maria, p: Payment, changes: Partial<PaymentInput>, reason: string) =>
    api.amend(p.paymentId, { ...p, ...changes, reason, expectedVersion: p.version })

  step('Incluindo pagamentos…')
  const rent = await register({ amount: 1500, currency: 'BRL', paymentDate: '2026-11-05', method: 'Pix', description: 'Aluguel novembro' })
  const internet = await register({ amount: 89.9, currency: 'BRL', paymentDate: '2026-11-10', method: 'CreditCard', description: 'Internet' })
  const gym = await register({ amount: 120, currency: 'BRL', paymentDate: '2026-11-12', method: 'DebitCard', description: 'Academia' })
  const power = await register({ amount: 230.45, currency: 'BRL', paymentDate: '2026-11-15', method: 'BankSlip', description: 'Conta de luz' })

  step('Alterando o aluguel…')
  await amend(maria, await maria.get(rent), { amount: 1550 }, 'Valor com multa por atraso')
  await amend(joao, await joao.get(rent), { paymentDate: '2026-11-07', method: 'BankTransfer' }, 'Data e forma de pagamento erradas')

  step('Corrigindo a conta de luz…')
  await amend(joao, await joao.get(power), { amount: 213.8, description: 'Conta de luz (outubro)' }, 'Era a fatura de outubro')

  step('Excluindo e restaurando…')
  await ana.remove(internet, 'Lançado em duplicidade', null)
  await maria.remove(gym, 'Plano cancelado', null)
  await joao.restore(gym, 'Exclusão indevida, o plano segue ativo', null)

  step('Pronto!')
  return rent
}
