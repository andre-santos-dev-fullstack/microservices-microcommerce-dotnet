# Cenários de observabilidade: resultados

Cenários executados no ambiente completo (`docker compose up -d`), com as requisições passando pelo gateway.
Os números abaixo são os observados numa execução real. Tempos variam de máquina para máquina; o que importa
é a forma: o que muda em cada sinal e como chegar à causa.

Em todos os cenários a investigação usa os três sinais, ligados entre si:

- **Métricas** (Prometheus): *que* algo mudou, e quanto.
- **Traces** (Tempo): *onde*: qual serviço, qual chamada, quanto tempo cada trecho levou.
- **Logs** (Loki): *por quê*: a mensagem e a exceção, filtradas pelo `trace_id` do trace.

Para localizar o trace de uma requisição específica, envie um `X-Correlation-Id` e busque no Tempo (Grafana →
Explore → Tempo → TraceQL): `{ span.correlation.id = "<id>" }`. Pedidos também podem ser buscados pelo ID:
`{ span.order.id = "<id>" }`.

## 1. Pedido com sucesso

**Como reproduzir:** `POST /api/orders` pelo gateway (porta 5000) com um produto em estoque.

| Sinal | Resultado |
|---|---|
| HTTP | 201 em 449 ms |
| Trace | 18 spans em 4 serviços, nenhum com erro: gateway → Order (`order.create` → `catalog.validate-items` → 2 chamadas ao Catalog, cada uma com sua consulta ao PostgreSQL) → outbox → `OrderCreated send` → Notification (`receive` → `process` → `notification.process`) |
| Logs | 6 linhas de 3 serviços com o mesmo `trace_id` (pedido registrado, evento recebido, e-mail simulado com o endereço mascarado, notificação concluída) |
| Métricas | `microcommerce_orders_created_total`, `microcommerce_notifications_sent_total` e as requisições HTTP 201 do Order incrementadas |

**No Grafana:** *Distributed Tracing* → tabela "Criação de pedidos"; *Overview* → "Pedidos por minuto".

## 2. Catalog Service indisponível

**Como reproduzir:** `docker compose stop catalog-service`; criar um pedido; listar produtos pelo gateway.
Para voltar: `docker compose up -d catalog-service`.

| Sinal | Resultado |
|---|---|
| HTTP | Pedido: **503** em ~9 s (ProblemDetails "Catálogo indisponível"). Listagem pelo gateway: **502** |
| Trace | `order.create` com erro ("O Catalog Service está indisponível") e as **4 tentativas** de `GET` ao Catalog, cada uma falhando em ~35 ms; os ~8 s vêm do backoff entre elas |
| Logs | 3 avisos `OnRetry` do Polly e "Falha ao consultar o Catalog Service" no Order |
| Métricas | `microcommerce_orders_rejected_total{reason="catalog_unavailable"}` = 1; 503 no Order; 502 no gateway; 4 erros de cliente HTTP `error_type="name_resolution_error"`; 3 eventos `OnRetry` (Polly); readiness do Catalog = FORA |

**Leitura:** 503 (dependência fora) e não 500 (erro do serviço) nem 422 (erro do cliente). O trace mostra que o
tempo de resposta veio das tentativas da política de resiliência, não de processamento.

**No Grafana:** *Overview* → "Serviços (readiness)" e "Respostas 4xx e 5xx"; *Services Performance* →
"Chamadas HTTP de saída com erro" e "Resiliência (Polly)"; *Distributed Tracing* → "Traces com erro".

## 3. RabbitMQ indisponível

**Como reproduzir:** `docker compose stop rabbitmq`; criar um pedido; aguardar; `docker compose up -d rabbitmq`.

| Sinal | Resultado |
|---|---|
| HTTP | **201** em 88 ms: o pedido é aceito com o broker fora |
| Outbox | 1 evento retido em `OutboxMessage`; **após 45 s, continua lá** |
| Saúde | Order: `/health/ready` **200** e `/health` **Degraded** (check `order-outbox`: evento retido há mais de 30 s). Notification: `/health/ready` **503** (FORA no painel) |
| Logs | "Connection Failed: rabbitmq://rabbitmq/" no Order e no Notification |
| Trace | 4 spans `outbox process` com erro ("A task was canceled", ~10 s cada); o 5º, com o broker de volta, faz o `send`. O consumo no Notification aparece **no mesmo trace**, 56 s depois de criado o pedido (22 spans) |
| Depois | Outbox esvaziado, notificação processada |

**Confirmação de publicação:** o evento não é considerado entregue sem confirmação do broker. O MassTransit usa
*publisher confirms* com o RabbitMQ, e o outbox só remove a mensagem depois do envio confirmado: durante a queda,
todas as tentativas falharam e a mensagem permaneceu na tabela.

**No Grafana:** *Overview* → "Serviços (readiness)"; *RabbitMQ Monitoring* → "Publicação pelo outbox";
*Distributed Tracing* → o trace do pedido mostra as tentativas do outbox.

## 4. Notification Service indisponível

**Como reproduzir:** `docker compose stop notification-service`; criar 3 pedidos; `docker compose up -d notification-service`.

| Sinal | Resultado |
|---|---|
| HTTP | 3 × **201** (~70 ms): o Order não percebe a queda |
| Fila | `notification-order-created`: **3 mensagens prontas, 0 consumidores** (RabbitMQ e Prometheus) |
| Trace | Termina em `OrderCreated send` (publicado, sem consumo, 15 spans). Depois de religar o serviço, **o mesmo trace** ganha os spans de consumo (18 spans) |
| Depois | Fila esvaziada; as 3 notificações processadas |

**Leitura:** o desacoplamento pela fila em ação: o produtor segue funcionando e o consumidor processa o atraso
quando volta, sem perda.

**No Grafana:** *RabbitMQ Monitoring* → "Mensagens prontas por fila" e "Consumidores por fila"; *Overview* →
"Serviços (readiness)".

## 5. Lentidão: qual serviço é o responsável?

**Como reproduzir:** subir com o arquivo de experimentos, que coloca o Toxiproxy entre Order e Catalog e entre
Catalog e PostgreSQL, sem alterar o código:

```bash
docker compose -f docker-compose.yml -f docker-compose.chaos.yml up -d
```

Ligar e desligar a latência pela API de controle (só no localhost):

```bash
# Rede lenta entre Order e Catalog (+1500 ms)
curl -X POST http://127.0.0.1:8474/proxies/catalog-http/toxics -H "Content-Type: application/json" \
  -d '{"name":"lentidao","type":"latency","stream":"downstream","attributes":{"latency":1500}}'
curl -X DELETE http://127.0.0.1:8474/proxies/catalog-http/toxics/lentidao

# Banco lento para o Catalog (+500 ms)
curl -X POST http://127.0.0.1:8474/proxies/catalog-postgres/toxics -H "Content-Type: application/json" \
  -d '{"name":"lentidao","type":"latency","stream":"downstream","attributes":{"latency":500}}'
curl -X DELETE http://127.0.0.1:8474/proxies/catalog-postgres/toxics/lentidao
```

Voltar ao normal: `docker compose up -d --remove-orphans`.

| Variante | Pedido | Chamada do Order ao Catalog (cliente) | No Catalog (servidor) | PostgreSQL | Fora do Catalog |
|---|---|---|---|---|---|
| Linha de base | 83 ms | 3 ms | 2 ms | 1 ms | 1 ms |
| A: rede lenta | 3,4 s | **1503 ms** | **2 ms** | 1 ms | **1501 ms** |
| B: banco lento | 1,1 s | 504 ms | **503 ms** | **502 ms** | 1 ms |

**Como o trace aponta o responsável:** compare a duração do span de **cliente** (a chamada vista pelo Order)
com a do span de **servidor** (o mesmo pedido visto pelo Catalog):

- **A:** o Catalog respondeu em 2 ms, mas o Order esperou 1,5 s. O tempo se perdeu **entre** os serviços (rede,
  proxy, DNS), não no código do Catalog.
- **B:** cliente e servidor levaram ~500 ms, e quase tudo está no span `postgresql` dentro do Catalog. O
  responsável é **o banco**.

Nas métricas, o p95 das chamadas HTTP do Order e o das operações de banco do Catalog sobem (*Services
Performance* → "Chamadas HTTP de saída: latência p95" e "Banco de dados: latência p95").

## 6. Mensagem envenenada (falha de consumo)

**Como reproduzir:** publicar no exchange `MicroCommerce.Contracts.Orders:OrderCreated` (painel do RabbitMQ →
Exchanges → Publish message) um `OrderCreated` sem `customerEmail`, no envelope do MassTransit
(`content_type: application/vnd.masstransit+json`).

| Sinal | Resultado |
|---|---|
| Fila | A mensagem vai para `notification-order-created_error`, criada nesse momento; nenhuma se perde |
| Métricas | `messaging_masstransit_consume_errors_ea_total{exception_type="NullReferenceException"}` = 4 (1 tentativa + 3 retries) e `microcommerce_notifications_failed_total` = 4; `rabbitmq_queue_messages{queue="…_error"}` = 1 |
| Trace | 4 spans `notification.process` (tentativas 1 a 4) com erro, os spans do MassTransit com o evento de exceção (tipo e pilha) e o `Fault<OrderCreated>` publicado |
| Logs | 8 linhas (recebido + aviso por tentativa) com `exception_type`, `exception_message`, `exception_stacktrace`, `EventId`, `OrderId` e `CorrelationId` |

**Tratar a fila de erro:** no painel do RabbitMQ (http://localhost:15672), a fila `notification-order-created_error`
mostra as mensagens. Depois de corrigir a causa, elas podem ser movidas de volta para a fila principal (plugin
*shovel* ou reenvio manual) ou descartadas com **Purge Messages**.

**No Grafana:** *RabbitMQ Monitoring* → "Mensagens em filas de erro" (vermelho) e "Consumo (Notification)", com
as falhas por tipo de exceção.

## Problemas encontrados pelos cenários (e corrigidos)

| Problema | Causa | Correção |
|---|---|---|
| Serviço parado aparecia **NO AR** por até 5 minutos | O exportador Prometheus do Collector continuava expondo o último valor do `httpcheck` por 5 min (`metric_expiration`) | `metric_expiration: 30s`; painel de saúde com `min` (a série de falha prevalece sobre a anterior) |
| A falha só aparecia ~30 s depois da queda | Com o container parado, a verificação só falhava no timeout padrão do cliente HTTP | `timeout: 5s` nos alvos do `httpcheck`: falha visível em ~10 s, recuperação em ~20 s |
| Milhares de traces isolados do Npgsql | O serviço de entrega do outbox consulta o banco a cada segundo, fora de qualquer requisição | Processor que descarta spans do Npgsql sem pai (etapa 1) |
