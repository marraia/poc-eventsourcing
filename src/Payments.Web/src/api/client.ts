/** Erro HTTP no formato ProblemDetails (RFC 9457), como a API devolve. */
export class ApiError extends Error {
  readonly status: number
  readonly title: string

  constructor(status: number, title: string, detail: string) {
    super(detail)
    this.status = status
    this.title = title
  }

  get isConflict() {
    return this.status === 409
  }
}

interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT'
  body?: unknown
  userId: string
}

export async function request<T>(path: string, { method = 'GET', body, userId }: RequestOptions): Promise<T> {
  const response = await fetch(`/api${path}`, {
    method,
    headers: {
      'Content-Type': 'application/json',
      'X-User-Id': userId, // vai para metadata.performedBy de cada evento
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  })

  if (!response.ok) {
    const problem = await response.json().catch(() => ({}))
    throw new ApiError(
      response.status,
      problem.title ?? response.statusText,
      problem.detail ?? `Falha na chamada (HTTP ${response.status}). A API está rodando?`,
    )
  }

  if (response.status === 204) return undefined as T
  return (await response.json()) as T
}
