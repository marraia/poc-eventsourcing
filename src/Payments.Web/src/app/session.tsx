import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { createPaymentsApi, type PaymentsApi } from '../api/paymentsApi'

export const DEMO_USERS = ['maria', 'joao', 'ana'] as const
/** Cliente com pagamentos que já existiam na tabela payments (script docker/mysql/init) e viraram PaymentImported. */
export const DEMO_CUSTOMER_ID = '22222222-2222-2222-2222-222222222222'

interface Session {
  userId: string
  setUserId: (id: string) => void
  customerId: string
  setCustomerId: (id: string) => void
  api: PaymentsApi
  /** Muda sempre que um comando grava eventos; as consultas dependem dele para se atualizar. */
  dataVersion: number
  notifyDataChanged: () => void
}

const SessionContext = createContext<Session | null>(null)

function usePersistentState(key: string, initial: string) {
  const [value, setValue] = useState(() => localStorage.getItem(key) ?? initial)
  useEffect(() => localStorage.setItem(key, value), [key, value])
  return [value, setValue] as const
}

export function SessionProvider({ children }: { children: ReactNode }) {
  const [userId, setUserId] = usePersistentState('payments.userId', 'maria')
  const [customerId, setCustomerId] = usePersistentState('payments.customerId', DEMO_CUSTOMER_ID)
  const [dataVersion, setDataVersion] = useState(0)

  const api = useMemo(() => createPaymentsApi(userId), [userId])
  const notifyDataChanged = useCallback(() => setDataVersion((v) => v + 1), [])

  const value = useMemo(
    () => ({ userId, setUserId, customerId, setCustomerId, api, dataVersion, notifyDataChanged }),
    [userId, setUserId, customerId, setCustomerId, api, dataVersion, notifyDataChanged],
  )

  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>
}

export function useSession() {
  const session = useContext(SessionContext)
  if (!session) throw new Error('useSession deve ser usado dentro de <SessionProvider>')
  return session
}
