-- Simula a tabela "payments" que JÁ EXISTE na aplicação real e da qual vários processos dependem.
-- Repare: NÃO há coluna de versão, NÃO há colunas de auditoria e o DELETE é físico.
-- O event store usa tabelas novas (criadas pela aplicação) e nunca altera a estrutura desta tabela.

CREATE TABLE IF NOT EXISTS payments (
  payment_id   CHAR(36)      NOT NULL PRIMARY KEY,
  customer_id  CHAR(36)      NOT NULL,
  amount       DECIMAL(18,2) NOT NULL,
  currency     CHAR(3)       NOT NULL,
  payment_date DATE          NOT NULL,
  method       VARCHAR(20)   NOT NULL,
  description  VARCHAR(250)  NULL,
  cost_center  VARCHAR(20)   NULL,   -- coluna que só o legado usa: o domínio não conhece, mas o Restore precisa preservá-la
  INDEX ix_payments_customer (customer_id, payment_date)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Pagamentos "antigos", gravados antes do event store existir (viram PaymentImported na carga inicial).
INSERT INTO payments (payment_id, customer_id, amount, currency, payment_date, method, description, cost_center) VALUES
  ('0b7e3c10-0000-4000-8000-000000000001', '22222222-2222-2222-2222-222222222222', 980.00,  'BRL', '2026-09-05', 'BankSlip',     'Aluguel setembro',   'CC-100'),
  ('0b7e3c10-0000-4000-8000-000000000002', '22222222-2222-2222-2222-222222222222', 980.00,  'BRL', '2026-10-05', 'BankSlip',     'Aluguel outubro',    'CC-100'),
  ('0b7e3c10-0000-4000-8000-000000000003', '22222222-2222-2222-2222-222222222222', 149.90,  'BRL', '2026-10-12', 'CreditCard',   'Plano de internet',  'CC-200'),
  ('0b7e3c10-0000-4000-8000-000000000004', '22222222-2222-2222-2222-222222222222', 2350.40, 'BRL', '2026-10-20', 'BankTransfer', 'Fornecedor ACME',    'CC-300');
