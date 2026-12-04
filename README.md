# POC — Pagamentos com Event Sourcing (.NET 10 + MongoDB)

API para incluir, alterar e excluir pagamentos, guardando **tudo** o que o cliente fez.
Em vez de sobrescrever um registro, cada operação vira um **evento imutável**. O estado atual,
o histórico, a "viagem no tempo" e a comparação entre versões são todos derivados desses eventos.

> **Na aplicação real, os dados de pagamento ficam no MySQL e o Event Sourcing vem de outra base, o MongoDB.**
> Nesta POC só existe o MongoDB. Como as duas bases convivem (MySQL como projeção dos eventos, ou MySQL como
> fonte com Outbox/CDC alimentando o MongoDB) está explicado na
> [seção 9 da documentação](docs/event-sourcing.md#9-na-aplicação-real-dados-no-mysql-histórico-no-mongodb).

## Como rodar

### Tudo no Docker (recomendado)

Pré-requisito: apenas Docker.

```bash
docker compose up -d --build
```

| Serviço | Endereço |
|---|---|
| Frontend | http://localhost:5173 |
| API (Scalar) | http://localhost:5097/scalar |
| MongoDB | `mongodb://localhost:17018` (banco `payments`, coleção `events`) |

Para parar: `docker compose down`. Para apagar também os eventos gravados: `docker compose down -v`.

No Docker, o frontend é servido por um **nginx**, que repassa `/api/*` para o container da API,
fazendo o mesmo papel do proxy do Vite.

### Problemas comuns no `docker compose up`

| Sintoma | Causa provável | Solução |
|---|---|---|
| `NU1301: Unable to load the service index for source https://api.nuget.org/...` ou timeout no `dotnet restore` | o container não chega ao nuget.org: proxy corporativo, DNS, VPN ou IPv6 | **Proxy:** configure em Docker Desktop → *Settings → Resources → Proxies*; o Docker repassa ao build. **DNS:** adicione `"dns": ["8.8.8.8", "1.1.1.1"]` em *Settings → Docker Engine* e reinicie o Docker. Teste com `docker run --rm mcr.microsoft.com/dotnet/sdk:10.0 curl -sI https://api.nuget.org/v3/index.json` |
| `UntrustedRoot` / `The SSL connection could not be established` no `dotnet restore` ou no `npm ci` | a rede ou o antivírus inspeciona o HTTPS (Zscaler, Fortinet, proxy corporativo, Kaspersky, Avast...) e o container não confia no certificado | rode `powershell -ExecutionPolicy Bypass -File scripts\export-certificate.ps1` e depois `docker compose build --no-cache`. Detalhes em [`certs/README.md`](certs/README.md) |
| `no matching manifest for windows/amd64` | Docker Desktop no modo *Windows containers* | clique com o botão direito no ícone do Docker → *Switch to Linux containers* |
| `Additional property name is not allowed` | Compose v1 antigo (`docker-compose` com hífen) | use o Compose v2: `docker compose` (com espaço), que já vem com o Docker Desktop atual |
| `port is already allocated` (5173, 5097 ou 17018) | outra aplicação usando a porta | pare a aplicação ou mude a porta da esquerda em `docker-compose.yml` (ex.: `"5174:80"`) |
| `COPY failed: ... src/Payments.Domain/...: not found` | build rodado de dentro de `src/Payments.Api` | rode `docker compose up -d --build` **na raiz do repositório** |

> Nos logs do build aparecem caminhos como `/source/src/Payments.Domain/...`. Isso é esperado:
> `/source` é a pasta de trabalho dentro do container e `src/` é a pasta do repositório.

### Desenvolvimento local (hot reload)

Pré-requisitos: Docker, .NET 10 SDK e Node 20+.

```bash
docker compose up -d mongo                                    # só o banco
dotnet run --project src/Payments.Api --launch-profile http   # API em http://localhost:5097

cd src/Payments.Web
npm install                                                   # só na primeira vez
npm run dev                                                   # Frontend em http://localhost:5173
```

Se os containers `api` e `web` estiverem rodando, pare-os antes (`docker compose stop api web`), porque usam as mesmas portas.

- No modo local, o frontend chama a API pelo proxy do Vite (`/api/*` → `:5097`), sem CORS.
- UI da API (Scalar): http://localhost:5097/scalar
- Exemplos de chamadas: [`Payments.http`](Payments.http)
- **Como o Event Sourcing funciona aqui:** [`docs/event-sourcing.md`](docs/event-sourcing.md) (ou abra [`docs/event-sourcing.html`](docs/event-sourcing.html) no navegador)
- Testes: `dotnet test`
- Para ver os eventos pelo Compass ou mongosh: `mongodb://localhost:17018`, banco `payments`, coleção `events`

O header `X-User-Id` identifica quem fez a operação. Na POC é um header; em produção viria do token.

## Frontend: o que dá para emular

| Recurso na tela | O que demonstra | Endpoint |
|---|---|---|
| Seletor **"Agindo como"** (maria, joao, ana) | quem fez cada operação (`metadata.performedBy`) | header `X-User-Id` |
| **Gerar cenário de exemplo** | cria um cliente novo com 4 pagamentos, 3 alterações, 2 exclusões e 1 restauração, feitas por usuários diferentes | vários comandos |
| **+ Novo / Alterar / Excluir / Restaurar** | cada ação grava um evento; excluir pede motivo e não apaga nada | `POST`, `PUT`, `/delete`, `/restore` |
| **Simular alteração concorrente** (no formulário de alteração) | outro usuário grava antes de você; ao salvar, a API responde **409** e oferece recarregar a versão atual | `expectedVersion` |
| Aba **Histórico** | cada versão com o diff `de → para`, autor, data e motivo | `/history` |
| Aba **Viagem no tempo** | um controle deslizante mostra o estado exato em qualquer versão | `?version=N` |
| Aba **Comparar versões** | diff entre duas versões quaisquer, com os campos alterados destacados | `/compare` |
| Aba **Eventos brutos** | os documentos como estão no MongoDB: a fonte da verdade | `/events` |
| Página **Auditoria do cliente** | tudo o que o cliente fez, com resumo e filtros por período e tipo de operação | `/payments/audit` |

### Organização do frontend (React 19 + TypeScript + Vite, sem outras dependências)

```
src/Payments.Web/src/
  api/          contratos (types.ts), fetch com ProblemDetails (client.ts) e cliente tipado (paymentsApi.ts)
  app/          App, Header, sessão (usuário/cliente/cliente HTTP) e toasts
  components/   peças reutilizáveis: Modal, badges, lista de mudanças, feedback
  features/
    payments/   lista, detalhe, abas (histórico, viagem no tempo, comparação, eventos), diálogos, cenário
    audit/      trilha de auditoria do cliente
  lib/          formatação pt-BR e hook useAsync
```

Padrões que valem levar para o projeto real:
- **Comandos e consultas separados também no front.** Depois de um comando, `notifyDataChanged()` faz as consultas recarregarem.
- **`expectedVersion` sempre enviado** com a versão que o usuário estava vendo, e tratamento do 409 com "recarregar a versão atual".
- **Erros da API tipados** (`ApiError`, a partir do ProblemDetails), com mensagem de negócio exibida ao usuário.
- **Exibição do diff baseada em metadados de campo** (`FIELD_LABELS`, `formatFieldValue`). Para um campo novo no diff, basta acrescentar um rótulo.

## Arquitetura (Clean Architecture)

```
src/
  Payments.Domain          Agregado Payment, eventos, value objects, PaymentComparer (sem dependências)
  Payments.Application     Casos de uso (1 classe por comando/consulta), PaymentTimeline, IEventStore
  Payments.Infrastructure  MongoEventStore, serialização, repositório event-sourced
  Payments.Api             Minimal API, ProblemDetails, contexto do usuário
  Payments.Web             Frontend React + TypeScript para emular os cenários
tests/
  Payments.Tests           Domínio (Given/When/Then), comparação e fluxos com event store em memória
```

As dependências apontam para dentro: `Api → Application/Infrastructure → Domain`.

```mermaid
flowchart LR
    C[Cliente] -->|POST / PUT / delete| API
    API --> H[Command handler]
    H -->|carrega eventos| ES[(Mongo: events)]
    H -->|Payment.Amend / Delete| AGG[Agregado Payment]
    AGG -->|novo evento| ES
    C -->|history / compare / audit| Q[Query handler]
    Q -->|lê stream| ES
    Q -->|replay + PaymentComparer| R[Diff por versão]
```

## Eventos

| Evento | Quando | Dados |
|---|---|---|
| `PaymentRegistered` | inclusão | valor, moeda, data, método, descrição |
| `PaymentAmended` | alteração | novos valores + motivo (opcional) |
| `PaymentDeleted` | exclusão | motivo (obrigatório) |
| `PaymentRestored` | desfazer exclusão | motivo (opcional) |

Cada evento é gravado com metadados: `occurredAt`, `performedBy` e `correlationId`.

**Excluir não apaga nada do banco.** O pagamento só sai das consultas, e o histórico continua disponível.

## Endpoints

| Método | Rota | O que faz |
|---|---|---|
| POST | `/customers/{customerId}/payments` | inclui um pagamento |
| GET | `/customers/{customerId}/payments?includeDeleted=` | lista o estado atual |
| GET | `/customers/{customerId}/payments/audit?from=&to=&changeType=` | **tudo o que o cliente fez**, em ordem cronológica, com o diff de cada operação e um resumo |
| GET | `/payments/{id}?version=` | estado atual ou numa versão passada |
| PUT | `/payments/{id}` | altera |
| POST | `/payments/{id}/delete` | exclui (lógico) |
| POST | `/payments/{id}/restore` | restaura |
| GET | `/payments/{id}/history` | cada versão: tipo, quem, quando, motivo e campos alterados (de → para) |
| GET | `/payments/{id}/compare?from=&to=` | diff entre duas versões quaisquer |
| GET | `/payments/{id}/events` | eventos brutos do stream, como gravados no event store |

Exemplo de entrada do histórico:

```json
{
  "version": 3,
  "changeType": "Amended",
  "occurredAt": "2026-12-04T18:59:06.655+00:00",
  "performedBy": "joao",
  "reason": "Data errada",
  "changes": [
    { "field": "paymentDate", "from": "2026-11-05", "to": "2026-11-07" },
    { "field": "method", "from": "Pix", "to": "BankTransfer" }
  ]
}
```

## Decisões de design

- **Diff calculado na leitura, não gravado no evento.** O evento guarda o fato (os novos valores).
  O diff vem da reprodução do stream (`Payment.ReplayVersions`) mais o `PaymentComparer`.
  Isso permite comparar quaisquer duas versões, e não só versões vizinhas.
- **Concorrência otimista.** O índice único `(streamId, version)` no Mongo impede duas gravações
  na mesma versão. O `expectedVersion`, quando enviado, evita que alguém sobrescreva sem perceber
  uma alteração feita por outra pessoa (resposta 409).
- **Eventos antigos nunca são revalidados.** `PaymentDetails.FromHistory` não aplica regras atuais,
  então mudar uma validação não impede carregar o histórico.
- **Nomes de evento estáveis** (`payment-amended`) no banco, mapeados em `EventTypeRegistry`.
  Assim, renomear uma classe C# não quebra a leitura de eventos já gravados.
- **Alteração sem mudança real é rejeitada (422)**, para não poluir o histórico.
- **Erros** seguem ProblemDetails: 422 para regra de negócio, 404 para não encontrado, 409 para conflito.

## Próximos passos para produção

- **Projeção (read model)** para listagem e auditoria: na aplicação real, a tabela `payments` do MySQL (veja a seção 9 da documentação). Hoje essas consultas reidratam todos os streams
  do cliente, o que funciona bem até alguns milhares de eventos por cliente.
- **Outbox** para publicar eventos de integração (ex.: notificar outro sistema sobre uma alteração).
- **Autenticação**: tirar `performedBy` do token, e não de um header.
- **Upcasting/versionamento** de eventos quando o schema evoluir.
- **LGPD**: crypto-shredding para dados pessoais nos eventos, se houver.

## Licença

[MIT](LICENSE)
