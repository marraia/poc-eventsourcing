# Event Sourcing neste projeto: como saber tudo o que aconteceu com cada pagamento

> Este documento explica como o Event Sourcing funciona nesta POC. O foco é a pergunta principal:
> **"como saber todas as alterações e exclusões que o cliente fez nos pagamentos dele?"**
>
> **Na aplicação real**, os dados de pagamento ficam no **MySQL** e o Event Sourcing (o histórico) fica no
> **MongoDB**. A seção [9](#9-na-aplicação-real-dados-no-mysql-histórico-no-mongodb) explica como as duas bases convivem.

---

## 1. O problema

Num modelo tradicional (CRUD), a tabela de pagamentos guarda só **a última versão** de cada registro:

| Operação do cliente | O que acontece no banco (CRUD) | O que se perde |
|---|---|---|
| Inclui pagamento de R$ 1.500 | `INSERT` | — |
| Corrige para R$ 1.550 | `UPDATE amount = 1550` | que o valor era R$ 1.500 |
| Muda a data e o método | `UPDATE ...` | data e método originais |
| Exclui o pagamento | `DELETE` | **o registro inteiro** |

Depois disso, não há como responder:

- O cliente alterou esse pagamento? Quantas vezes?
- Qual era o valor original?
- Quem excluiu, quando e por quê?
- O que o cliente mudou nos pagamentos dele no último mês?

As soluções paliativas mais comuns são tabela de log, trigger de auditoria e colunas `updated_at`/`deleted_at`.
Todas têm o mesmo defeito: **o log é secundário**. Ele pode ficar dessincronizado, alguém pode esquecer de gravá-lo,
e ele raramente guarda o *motivo* da mudança.

## 2. A ideia do Event Sourcing

> **Em vez de guardar o estado, guardamos os fatos que levaram até ele.**

Pense num extrato bancário. O banco não guarda só o saldo: guarda cada lançamento, e o saldo é
a soma deles. Ninguém apaga um lançamento errado; faz-se um *estorno*, que é um novo lançamento.

Neste projeto:

- Cada operação do cliente vira um **evento**, um fato no passado e imutável.
- Os eventos de um pagamento formam o **stream** dele, numerado por **versão** (1, 2, 3...).
- O **estado atual** é calculado aplicando os eventos em ordem.
- **Nada é atualizado nem apagado** no banco. Só se acrescentam eventos (*append-only*).

Assim, **o histórico deixa de ser um log paralelo e passa a ser a própria fonte da verdade.**
Não existe estado sem histórico: se o pagamento existe, a história dele existe.

```
Estado(v) = aplicar(evento 1) → aplicar(evento 2) → ... → aplicar(evento v)
```

## 3. Os eventos de um pagamento

Ficam em `src/Payments.Domain/Payments/Events/PaymentEvents.cs`:

| Evento | Quando acontece | O que carrega |
|---|---|---|
| `PaymentRegistered` | o cliente inclui um pagamento | valor, moeda, data, método, descrição, cliente |
| `PaymentAmended` | o cliente altera um pagamento | **os novos valores** + motivo (opcional) |
| `PaymentDeleted` | o cliente exclui | motivo (**obrigatório**) |
| `PaymentRestored` | a exclusão é desfeita | motivo (opcional) |

```csharp
public sealed record PaymentAmended(
    Guid PaymentId, decimal Amount, string Currency, DateOnly PaymentDate,
    PaymentMethod Method, string? Description, string? Reason) : IDomainEvent;

public sealed record PaymentDeleted(Guid PaymentId, string Reason) : IDomainEvent;
```

Pontos importantes:

- **Excluir é um evento, não um `DELETE`.** O pagamento sai das listagens, mas toda a história continua lá,
  e ele pode até ser restaurado.
- Os nomes descrevem **o que aconteceu no negócio** (*Amended*, *Deleted*), não operações de banco (*Updated*).
- **Quem** e **quando** não ficam no evento. Ficam nos **metadados** do envelope (próxima seção).

## 4. Como um evento fica gravado no MongoDB

Coleção `events` do banco `payments` (`mongodb://localhost:17018`). Este é um documento real da POC:

```js
{
  _id: UUID('01a2426c-a724-...'),          // id do evento
  streamId: UUID('01a2426c-a1a9-...'),     // id do pagamento
  streamType: 'payment',
  version: 3,                               // 3º evento deste pagamento
  eventType: 'payment-amended',             // nome estável (não é o nome da classe C#)
  customerId: UUID('11111111-...'),         // permite buscar tudo de um cliente
  data: {                                   // o fato em si
    paymentId: UUID('01a2426c-a1a9-...'),
    amount: Decimal128('1550.00'),
    currency: 'BRL',
    paymentDate: '2026-11-07',
    method: 'BankTransfer',
    description: 'Aluguel novembro',
    reason: 'Data errada'
  },
  metadata: {                               // auditoria
    occurredAt: ISODate('2026-12-04T18:59:06.655Z'),
    performedBy: 'joao',
    correlationId: '0HNQI72L3VCD9:00000001'
  }
}
```

Índices criados na inicialização (`MongoIndexInitializer`):

| Índice | Para quê |
|---|---|
| `ux_stream_version` (único) em `streamId + version` | impede que duas operações gravem a mesma versão (concorrência) |
| `ix_customer_stream_version` em `customerId + streamId + version` | lê rápido todos os eventos de um cliente |

## 5. O caminho da escrita: incluir, alterar, excluir

Todo comando segue o mesmo roteiro:

```
1. Ler os eventos do stream           IEventStore.ReadStreamAsync
2. Reconstruir o pagamento            Payment.FromHistory(eventos)
3. Conferir a versão esperada         VersionGuard (opcional, 409 se divergir)
4. Executar a regra de negócio        payment.Amend(...) / Delete(...) / Restore(...)
5. O agregado gera um novo evento     Raise(new PaymentAmended(...))
6. Gravar só o evento novo            IEventStore.AppendAsync(expectedVersion)
```

Exemplo do caso de uso de alteração (`AmendPaymentHandler`):

```csharp
var payment = await repository.GetAsync(command.PaymentId, ct);   // passos 1 e 2
VersionGuard.EnsureExpectedVersion(payment, command.ExpectedVersion); // passo 3

var newDetails = PaymentDetails.Create(...);                       // valida os dados novos
payment.Amend(newDetails, command.Reason);                         // passos 4 e 5
await repository.SaveAsync(payment, ct);                           // passo 6
```

E a regra no agregado (`Payment.cs`):

```csharp
public void Amend(PaymentDetails newDetails, string? reason)
{
    EnsureNotDeleted("alterar");                 // pagamento excluído não pode ser alterado
    if (newDetails == Details)                   // nada mudou? então não há fato novo
        throw new DomainException("Nenhuma alteração foi informada...");

    Raise(new PaymentAmended(Id, newDetails.Amount, ..., reason));
}
```

Há uma separação importante dentro do agregado:

- **Métodos de comando** (`Amend`, `Delete`...) **decidem**: validam as regras e geram o evento.
- **`When(evento)`** **só aplica**: muda o estado, sem validar nada. É ele que roda ao reconstruir o histórico.

```csharp
protected override void When(IDomainEvent @event)
{
    switch (@event)
    {
        case PaymentRegistered e: Id = e.PaymentId; CustomerId = e.CustomerId; Details = ...; break;
        case PaymentAmended e:    Details = ...; break;
        case PaymentDeleted:      IsDeleted = true; break;
        case PaymentRestored:     IsDeleted = false; break;
    }
}
```

**Quem e quando:** o `EventSourcedPaymentRepository` monta os metadados no momento de gravar.
O usuário vem do `IRequestContext` (header `X-User-Id`) e a hora vem do `TimeProvider`.
Assim, **nenhum evento é gravado sem autor e sem data**.

## 6. O caminho da leitura: como as mudanças são descobertas

Esta é a parte que resolve o problema. **O diff não fica gravado.** Ele é **calculado** a partir dos eventos,
em três passos.

### Passo 1: reproduzir o stream e fotografar cada versão

`Payment.ReplayVersions(eventos)` aplica os eventos um a um e guarda um *snapshot* (fotografia)
do estado depois de cada um:

```csharp
public static IReadOnlyList<PaymentSnapshot> ReplayVersions(IEnumerable<IDomainEvent> history)
{
    var payment = new Payment();
    var snapshots = new List<PaymentSnapshot>();
    foreach (var @event in history)
    {
        payment.Apply(@event);
        snapshots.Add(payment.ToSnapshot());   // estado completo na versão N
    }
    return snapshots;
}
```

### Passo 2: comparar duas fotografias campo a campo

`PaymentComparer.Compare(antes, depois)` devolve só os campos que mudaram, com o valor anterior e o novo:

```csharp
AddIfChanged(changes, "amount",      from?.Details.Amount,      to.Details.Amount);
AddIfChanged(changes, "currency",    from?.Details.Currency,    to.Details.Currency);
AddIfChanged(changes, "paymentDate", from?.Details.PaymentDate, to.Details.PaymentDate);
AddIfChanged(changes, "method",      from?.Details.Method,      to.Details.Method);
AddIfChanged(changes, "description", from?.Details.Description, to.Details.Description);
AddIfChanged(changes, "isDeleted",   from.IsDeleted,            to.IsDeleted);
```

A comparação é explícita, sem reflection. Se alguém renomear uma propriedade, o código para de compilar,
e a auditoria não quebra em silêncio.

### Passo 3: juntar o diff com os metadados

`PaymentTimeline` (camada Application) junta tudo: para cada evento, compara a versão `N-1` com a `N`
e acrescenta **tipo da operação, quem, quando e motivo**. O resultado é uma `HistoryEntry`.

### Exemplo real, passo a passo

O pagamento "Aluguel novembro" passou por estas operações:

| Versão | Evento | Quem | Estado depois do evento | Diff em relação à versão anterior |
|---|---|---|---|---|
| 1 | `PaymentRegistered` | maria | R$ 1.500 · 05/11 · Pix | todos os campos: `null → valor` |
| 2 | `PaymentAmended` "Valor com multa" | maria | **R$ 1.550** · 05/11 · Pix | `amount: 1500 → 1550` |
| 3 | `PaymentAmended` "Data errada" | joao | R$ 1.550 · **07/11** · **Transferência** | `paymentDate: 05/11 → 07/11`, `method: Pix → BankTransfer` |
| 4 | `PaymentDeleted` "Lançado em duplicidade" | maria | **excluído** | `isDeleted: false → true` |

Comparando **versões não vizinhas** (`/compare?from=1&to=4`), as diferenças se acumulam:

```json
"changes": [
  { "field": "amount",      "from": 1500.00,      "to": 1550.00 },
  { "field": "paymentDate", "from": "2026-11-05", "to": "2026-11-07" },
  { "field": "method",      "from": "Pix",        "to": "BankTransfer" },
  { "field": "isDeleted",   "from": false,        "to": true }
]
```

## 7. As perguntas do negócio e onde estão as respostas

| Pergunta | Endpoint | O que devolve |
|---|---|---|
| O que aconteceu com **este** pagamento? | `GET /payments/{id}/history` | cada versão com tipo, quem, quando, motivo e campos `de → para` |
| Como ele estava **antes**? | `GET /payments/{id}?version=1` | o estado exato numa versão passada |
| O que mudou **entre** dois momentos? | `GET /payments/{id}/compare?from=1&to=3` | as duas fotografias e o diff acumulado |
| O que o cliente fez em **todos** os pagamentos dele? | `GET /customers/{id}/payments/audit` | linha do tempo cronológica e resumo |
| Quais pagamentos ele **excluiu**? | `.../audit?changeType=Deleted` | só as exclusões, com o motivo |
| O que ele **alterou no mês**? | `.../audit?from=2026-11-01&to=2026-11-30&changeType=Amended` | alterações no período |
| Quais pagamentos estão **ativos hoje**? | `GET /customers/{id}/payments` | estado atual, sem os excluídos |
| E os excluídos? | `GET /customers/{id}/payments?includeDeleted=true` | todos, marcados com `isDeleted` |

### A trilha de auditoria do cliente

`GET /customers/{customerId}/payments/audit` é a visão mais completa do problema. Ela:

1. lê **todos** os eventos do cliente (`ReadByCustomerAsync`);
2. agrupa por pagamento e monta a `PaymentTimeline` de cada um;
3. junta todas as entradas numa única linha do tempo, em ordem cronológica;
4. aplica os filtros (`from`, `to`, `changeType`) e calcula um resumo:

```json
"summary": { "paymentsAffected": 2, "registered": 2, "amended": 2, "deleted": 1, "restored": 0 }
```

> **Detalhe sutil:** o filtro de período é aplicado **depois** de montar o diff. Se uma alteração
> aconteceu em dezembro, mas o valor anterior foi gravado em novembro, o diff continua correto
> (`1500 → 1550`), mesmo pedindo só dezembro. Um log comum filtrado por data não teria o "antes".

## 8. Garantias que o desenho oferece

| Garantia | Como é obtida |
|---|---|
| **Nada se perde** | o event store só recebe inserções; exclusão é um evento (`PaymentDeleted`) |
| **Toda mudança tem autor, data e motivo** | metadados gravados pelo repositório em todo evento; exclusão exige motivo |
| **Ninguém sobrescreve a alteração do outro sem saber** | índice único `(streamId, version)` e `expectedVersion` opcional (409 Conflict) |
| **O histórico não fica poluído** | alteração sem mudança real é rejeitada (422) |
| **Histórico antigo sempre carrega** | `PaymentDetails.FromHistory` não revalida; regras novas valem só para operações novas |
| **Renomear classes não quebra o banco** | nomes estáveis (`payment-amended`) no `EventTypeRegistry` |
| **O diff é sempre coerente com o estado** | estado e diff saem da mesma fonte: os eventos |

## 9. Na aplicação real: dados no MySQL, histórico no MongoDB

> **Na aplicação real, o dado de pagamento (estado atual) está no MySQL.
> O Event Sourcing, ou seja, o histórico de tudo o que aconteceu, vem de outra base: o MongoDB.**

Nesta POC só existe o MongoDB: o estado atual é **calculado** a partir dos eventos a cada consulta.
Na aplicação real, as telas, os relatórios e as integrações continuam lendo os pagamentos do **MySQL**,
como já fazem hoje, e o **MongoDB** passa a responder tudo o que envolve histórico.

### Quem responde o quê

| Pergunta | Base | Por quê |
|---|---|---|
| Quais pagamentos o cliente tem hoje? Qual o valor atual? | **MySQL** | estado atual, tabela relacional, consultas e relatórios rápidos |
| Listagens, filtros, somatórios, joins com outras tabelas do sistema | **MySQL** | é para isso que o banco relacional existe |
| O que mudou neste pagamento? Quem alterou ou excluiu, quando e por quê? | **MongoDB** | os eventos guardam cada fato, com autor, data e motivo |
| Como estava na versão 2? O que mudou entre a v1 e a v4? | **MongoDB** | replay dos eventos + `PaymentComparer` |
| Trilha de auditoria do cliente | **MongoDB** | todos os eventos do cliente, em ordem |

O ponto que define a arquitetura é **como as duas bases ficam em sincronia**. Isso depende de uma pergunta:
**quem grava no MySQL hoje?**

### Cenário A (recomendado): o MongoDB é a fonte da verdade e o MySQL é uma projeção

Vale quando **todas** as inclusões, alterações e exclusões de pagamento passam pela API event-sourced.

```
                       ┌──────────────────────┐
  Comando ──► API ───► │ MongoDB (events)     │  fonte da verdade, append-only
  (incluir,            └──────────┬───────────┘
   alterar,                       │ Change Stream (cada evento novo)
   excluir)                       ▼
                       ┌──────────────────────┐
                       │ Projetor             │  BackgroundService, idempotente, com checkpoint
                       └──────────┬───────────┘
                                  ▼
                       ┌──────────────────────┐
  Telas, relatórios ◄──│ MySQL (payments)     │  estado atual = "read model"
  e integrações        └──────────────────────┘
```

1. O comando grava **somente** o evento no MongoDB, exatamente como a POC já faz.
2. Um **projetor** acompanha os eventos novos (Change Streams do MongoDB) e atualiza a tabela `payments` no MySQL.
3. O projetor guarda até onde já processou (**checkpoint**). Se cair, retoma do ponto exato.
4. Se o MySQL for corrompido ou o formato da tabela mudar, ele pode ser **reconstruído do zero** reprocessando os eventos.

Exemplo de tabela no MySQL:

```sql
CREATE TABLE payments (
  payment_id   CHAR(36)      NOT NULL PRIMARY KEY,
  customer_id  CHAR(36)      NOT NULL,
  amount       DECIMAL(18,2) NOT NULL,
  currency     CHAR(3)       NOT NULL,
  payment_date DATE          NOT NULL,
  method       VARCHAR(20)   NOT NULL,
  description  VARCHAR(250)  NULL,
  is_deleted   TINYINT(1)    NOT NULL DEFAULT 0,
  version      INT           NOT NULL,          -- último evento aplicado (controle de idempotência)
  updated_at   DATETIME(3)   NOT NULL,
  updated_by   VARCHAR(100)  NOT NULL,
  INDEX ix_payments_customer (customer_id, is_deleted)
);

CREATE TABLE projection_checkpoints (
  projection   VARCHAR(100)  NOT NULL PRIMARY KEY,
  resume_token TEXT          NOT NULL,          -- posição no Change Stream do MongoDB
  updated_at   DATETIME(3)   NOT NULL
);
```

A coluna `version` torna o projetor **idempotente**: reprocessar um evento não causa efeito duplicado.

```sql
-- PaymentAmended versão 3: só aplica se a linha estiver exatamente na versão 2
UPDATE payments
   SET amount = @amount, payment_date = @paymentDate, method = @method, description = @description,
       version = 3, updated_at = @occurredAt, updated_by = @performedBy
 WHERE payment_id = @paymentId AND version = 2;
-- 0 linhas afetadas e version >= 3  → evento já aplicado: ignora
-- 0 linhas afetadas e version <  2  → faltou um evento: para e alerta
```

Esqueleto do projetor (na camada Infrastructure):

```csharp
internal sealed class MySqlPaymentProjection(
    IMongoCollection<EventDocument> events,
    IPaymentReadModelWriter mySql,          // UPDATEs/INSERTs acima
    ICheckpointStore checkpoints) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var options = new ChangeStreamOptions { ResumeAfter = await checkpoints.GetAsync("payments-mysql", ct) };
        var onlyInserts = new EmptyPipelineDefinition<ChangeStreamDocument<EventDocument>>()
            .Match(change => change.OperationType == ChangeStreamOperationType.Insert);

        using var cursor = await events.WatchAsync(onlyInserts, options, ct);
        await cursor.ForEachAsync(async change =>
        {
            await mySql.ApplyAsync(change.FullDocument, ct);                  // idempotente (coluna version)
            await checkpoints.SaveAsync("payments-mysql", change.ResumeToken, ct);
        }, ct);
    }
}
```

> **Requisito:** Change Streams exigem que o MongoDB rode como *replica set*. Pode ser de um nó só:
> `mongod --replSet rs0` + `rs.initiate()`.

Cuidados do cenário A:

- **Consistência eventual.** Entre gravar o evento e atualizar o MySQL há milissegundos de atraso.
  Uma tela que acabou de alterar pode ler pelo MongoDB, ou esperar a versão devolvida pelo comando aparecer no MySQL.
- **Regras de negócio nunca validam pelo MySQL.** As decisões são do agregado, que é carregado dos eventos.
- **Excluir no MySQL pode ser físico ou lógico.** Como o histórico está garantido no MongoDB, a linha pode até
  ser removida do MySQL (`DELETE`). Só mantenha `is_deleted` se as telas precisarem mostrar os excluídos.

### Cenário B: o MySQL continua sendo a fonte da verdade e o MongoDB recebe o histórico

Vale quando **sistemas legados gravam direto no MySQL** e não dá para fazer tudo passar pela API.
Nesse caso não é Event Sourcing "puro". É um **histórico de alterações capturado do MySQL**,
mas a leitura (histórico, diff, viagem no tempo, auditoria) funciona igual à da POC.

Há duas formas seguras de levar as mudanças ao MongoDB:

| | **Outbox transacional** | **CDC (Change Data Capture)** |
|---|---|---|
| Como funciona | na **mesma transação** do `UPDATE payments`, grava-se uma linha em `outbox_events` com o evento; um processo lê a outbox e grava no MongoDB | uma ferramenta (ex.: **Debezium**) lê o *binlog* do MySQL e transforma cada `INSERT`/`UPDATE`/`DELETE` em evento |
| Precisa mudar o código que grava? | sim, onde se grava o pagamento | não |
| Guarda o **motivo** e a **intenção**? | sim: o evento é escrito pela aplicação (`PaymentAmended` + motivo) | só se existirem colunas como `updated_by` e `change_reason` na tabela; senão vira "linha alterada" |
| Pega alterações feitas por fora (scripts, outro sistema)? | não | **sim**: tudo o que passa pelo binlog |
| Infra extra | uma tabela + um worker | Debezium + Kafka ou Debezium Server; binlog em `ROW` |

> **Recomendação para o cenário B:** use **Outbox** se todo o código que grava pagamentos pode ser ajustado.
> Use **CDC** se houver gravações que você não controla. Nos dois casos, adicione `updated_by` e `change_reason`
> na tabela; sem isso, o histórico mostra *o que* mudou, mas não *quem* nem *por quê*.

### O que nunca fazer: gravar nas duas bases na mesma requisição

```csharp
await mySql.UpdatePaymentAsync(payment);   // 1. funcionou
await mongo.AppendEventAsync(evt);         // 2. caiu a rede → o MySQL mudou e o histórico não sabe
```

Não existe transação entre MySQL e MongoDB. Qualquer falha entre as duas linhas (rede, deploy, timeout)
deixa as bases divergentes **sem ninguém perceber**, e a auditoria perde justamente o que deveria garantir.
Os cenários A e B existem para evitar isso: **sempre uma única gravação "de verdade"**, e a outra base
derivada dela de forma confiável e reprocessável.

### Comparando os cenários

| | **A: MongoDB é a fonte (projeção no MySQL)** | **B: MySQL é a fonte (Outbox/CDC para o MongoDB)** |
|---|---|---|
| Quando usar | as gravações passam todas pela API | há legado gravando direto no MySQL |
| Fonte da verdade | eventos no MongoDB | tabela no MySQL |
| Histórico completo e confiável | garantido por construção | depende de nenhuma gravação escapar da Outbox; com CDC é garantido |
| Motivo e autor de cada mudança | sempre | só se as colunas existirem ou a Outbox registrar |
| MySQL pode ser reconstruído do zero | sim (replay) | não, ele é o original |
| Complexidade | projetor + checkpoint | Outbox (simples) ou Debezium (mais infra) |

### Da POC para o cenário A: o que muda no código

| Hoje na POC | Na aplicação real |
|---|---|
| `MongoEventStore`, comandos, agregado, `PaymentComparer`, `PaymentTimeline` | **iguais** |
| `/history`, `/compare`, `?version=`, `/audit`, `/events` leem do MongoDB | **iguais** |
| `GetCustomerPaymentsHandler` reidrata todos os streams do cliente | passa a ler a tabela `payments` do **MySQL** (via `IPaymentReadModel`) |
| `GET /payments/{id}` (estado atual) reidrata o stream | pode ler do MySQL; com `?version=N` continua no MongoDB |
| não existe | `MySqlPaymentProjection` (BackgroundService) + `projection_checkpoints` |
| MongoDB standalone | MongoDB em **replica set** (Change Streams) |

O núcleo do Event Sourcing (eventos, agregado, diff e auditoria) **não muda**. O MySQL entra como uma
visão do estado atual, alimentada pelos eventos.

## 10. Limites desta POC e próximos passos

- **Desempenho das consultas do cliente.** Listagem e auditoria reconstroem todos os streams do cliente a cada chamada.
  Isso funciona bem até alguns milhares de eventos por cliente. Acima disso, o caminho é uma **projeção**:
  para o estado atual, a tabela `payments` no MySQL (seção 9); para a auditoria, uma coleção
  `payment_changes` no MongoDB, atualizada a cada evento.
- **Imutabilidade no banco.** A aplicação nunca altera eventos, mas um usuário com acesso ao Mongo poderia.
  Em produção, o usuário da aplicação deve ter permissão só de `insert`/`find` na coleção `events`.
- **Identidade.** `performedBy` vem do header `X-User-Id`; em produção deve vir do token autenticado.
- **Evolução dos eventos.** Se o formato de um evento mudar, usar *upcasting* (converter o evento antigo
  para o formato novo na leitura) em vez de editar documentos gravados.
- **Integração.** Para avisar outros sistemas sobre alterações, publicar eventos via **Outbox**.
- **LGPD.** Se os eventos tiverem dados pessoais, considerar *crypto-shredding*. O histórico é eterno,
  então é preciso um jeito de "esquecer" alguém sem apagar eventos.

## 11. Mapa do código

| Arquivo | Papel |
|---|---|
| `src/Payments.Domain/Abstractions/AggregateRoot.cs` | base: versão, eventos pendentes, `Raise`/`Apply`/`When` |
| `src/Payments.Domain/Payments/Payment.cs` | agregado: regras, `FromHistory`, `ReplayVersions` |
| `src/Payments.Domain/Payments/Events/PaymentEvents.cs` | os 4 eventos |
| `src/Payments.Domain/Payments/PaymentComparer.cs` | diff campo a campo |
| `src/Payments.Application/Payments/History/PaymentTimeline.cs` | junta replay, diff e metadados em `HistoryEntry` |
| `src/Payments.Application/Payments/Queries/*.cs` | histórico, comparação, viagem no tempo, auditoria |
| `src/Payments.Application/Payments/Commands/*.cs` | incluir, alterar, excluir, restaurar |
| `src/Payments.Infrastructure/EventStore/MongoEventStore.cs` | append com concorrência otimista e leitura de streams |
| `src/Payments.Infrastructure/Persistence/EventSourcedPaymentRepository.cs` | carrega e salva o agregado, grava os metadados |

## Glossário

- **Evento:** fato que já aconteceu, imutável (ex.: `PaymentAmended`).
- **Stream:** sequência de eventos de uma entidade; aqui, um por pagamento.
- **Versão:** posição do evento no stream (1, 2, 3...); também é a "versão" do pagamento.
- **Agregado:** objeto que aplica as regras de negócio e gera eventos (`Payment`).
- **Reidratar:** reconstruir o estado aplicando os eventos em ordem.
- **Snapshot:** aqui, a fotografia do estado numa versão (`PaymentSnapshot`).
- **Event store:** banco append-only de eventos (coleção `events` no MongoDB).
- **Concorrência otimista:** detectar, na gravação, que outra operação mudou o stream desde a leitura.
- **Projeção / read model:** visão de leitura derivada dos eventos, otimizada para consulta (na aplicação real, a tabela `payments` do MySQL).
- **Projetor:** processo que lê os eventos novos e atualiza a projeção.
- **Change Stream:** recurso do MongoDB que avisa, em ordem, cada documento inserido; exige replica set.
- **Outbox transacional:** tabela gravada na mesma transação do dado, para publicar eventos sem "dual write".
- **CDC (Change Data Capture):** captura das alterações de um banco pelo log dele (no MySQL, o binlog).
