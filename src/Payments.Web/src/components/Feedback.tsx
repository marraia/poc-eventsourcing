import type { ReactNode } from 'react'

export function ErrorBox({ error, action }: { error: Error; action?: ReactNode }) {
  return (
    <div className="error-box" role="alert">
      <div>{error.message}</div>
      {action}
    </div>
  )
}

export function Loading({ label = 'Carregando…' }: { label?: string }) {
  return <div className="loading">{label}</div>
}

export function Empty({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="empty">
      <strong>{title}</strong>
      {children}
    </div>
  )
}
