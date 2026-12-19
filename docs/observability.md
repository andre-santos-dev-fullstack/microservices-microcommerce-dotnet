# Observabilidade: conceitos e como se aplicam no MicroCommerce

Observabilidade é a capacidade de responder perguntas sobre o sistema em produção **sem precisar mudar o código
para isso**: o que está lento, o que está falhando, por quê, e para quem. Ela se apoia em três sinais, que só
rendem de verdade quando estão ligados entre si.

| Sinal | Responde | Ferramenta no projeto |
|---|---|---|
| Métricas | *Quanto?* Taxa, erros, latência, filas, ao longo do tempo | Prometheus |
| Traces | *Onde?* Por quais serviços uma requisição passou e quanto tempo levou em cada trecho | Tempo |
| Logs | *Por quê?* O que aconteceu, com a mensagem e a exceção | Loki |

O fluxo típico de investigação: um painel de métricas mostra o problema (5xx subindo, fila crescendo), um trace
mostra onde ele está (qual serviço, qual chamada), e os logs daquele trace mostram a causa.

## OpenTelemetry

OpenTelemetry é o padrão aberto de instrumentação: uma API e um SDK para gerar os três sinais, e um protocolo
(OTLP) para enviá-los. O código instrumenta uma vez e o destino é escolhido na configuração.

Nos serviços, a configuração comum está em
[`BuildingBlocks/Observability`](../src/BuildingBlocks/Observability/ObservabilityExtensions.cs). Cada serviço
declara só o que é dele:

```csharp
builder.AddObservability("order-service", observability =>
{
    observability.InstrumentOutgoingHttp = true; // chamadas ao Catalog
    observability.InstrumentNpgsql = true;
    observability.InstrumentMassTransit = true;  // publicação pelo outbox
    observability.ActivitySources.Add(OrderTelemetry.ActivitySourceName);
    observability.Meters.Add(OrderMetrics.MeterName);
    observability.Meters.Add("Polly");
});
```

| Serviço (`service.name`) | Instrumentação automática | Telemetria própria |
|---|---|---|
| `api-gateway` | ASP.NET Core, HttpClient (encaminhamento do YARP), runtime | — |
| `catalog-service` | ASP.NET Core, Npgsql, runtime | métrica de produtos cadastrados |
| `order-service` | ASP.NET Core, HttpClient, Npgsql, MassTransit, Polly, runtime | spans `order.create` e `catalog.validate-items`; métricas de pedidos |
| `notification-service` | ASP.NET Core, MassTransit, runtime | span `notification.process`; métricas de notificações |

Sem `OpenTelemetry:OtlpEndpoint` configurado, nada é exportado: é assim que os testes rodam sem Collector.

## Traces e distributed tracing

Um **trace** é a árvore de **spans** de uma operação. Cada span tem nome, início, duração, status (ok ou erro),
atributos e o span pai. Um trace distribuído junta spans de vários processos porque o identificador do trace
viaja junto com a operação.

**Propagação de contexto (W3C Trace Context).** O header `traceparent` (`00-<trace-id>-<span-id>-<flags>`) carrega
o trace adiante:

- **HTTP**: a instrumentação do HttpClient injeta o header em cada chamada; a do ASP.NET Core o lê na chegada.
  Vale para o gateway → serviço (YARP) e para o Order → Catalog.
- **RabbitMQ**: o MassTransit grava o contexto nos headers da mensagem e o restaura no consumo. Com o outbox, o
  contexto fica guardado junto com a mensagem na tabela: mesmo que a entrega aconteça minutos depois (broker fora),
  o consumo aparece **no mesmo trace** do pedido.

O caminho de um pedido, num único trace:

```text
api-gateway           POST /api/orders/{**catch-all}
  api-gateway           POST                                  (encaminhamento)
    order-service         POST api/orders
      order-service         order.create                       (span de negócio)
        order-service         catalog.validate-items           (span de negócio)
          order-service         GET  → catalog-service  GET api/products/{id}            → postgresql
          order-service         GET  → catalog-service  GET api/products/{id}/availability → postgresql
        order-service         outbox send → outbox process → OrderCreated send
          notification-service  notification-order-created receive → process
            notification-service  notification.process     (span de negócio)
        order-service         postgresql                      (gravação do pedido e do outbox)
```

**Spans próprios, sem duplicar.** Spans de negócio existem só onde a biblioteca não enxerga a operação inteira
(`order.create` agrupa validação, gravação e publicação). Publicação e consumo usam os spans do MassTransit.

**Cliente x servidor: como achar o responsável pela lentidão.** Cada chamada HTTP gera dois spans: o do cliente
(quem chama) e o do servidor (quem responde). Se o cliente esperou 1,5 s e o servidor levou 2 ms, o tempo se
perdeu **entre** eles (rede, proxy, DNS). Se os dois levaram 500 ms e o span `postgresql` dentro do servidor
também, o responsável é **o banco**. Os dois casos foram reproduzidos no
[cenário 5](observability-scenarios.md#5-lentidão-qual-serviço-é-o-responsável).

**Atributos úteis para busca** (TraceQL no Tempo):

| Atributo | Exemplo de busca |
|---|---|
| `order.id` | `{ span.order.id = "53d3f9cd-..." }` |
| `correlation.id` | `{ span.correlation.id = "e0fa2b4f-..." }` |
| status de erro | `{ status = error }` |
| duração | `{ trace:duration > 500ms }` |

## Métricas

Métricas são números agregados ao longo do tempo: baratas de guardar e ideais para dashboards e alertas, mas sem
o detalhe de cada requisição.

| Grupo | Exemplos (nome no Prometheus) | Origem |
|---|---|---|
| HTTP | `http_server_request_duration_seconds` (taxa, latência, status por rota), `http_client_request_duration_seconds` | ASP.NET Core e HttpClient |
| Banco | `db_client_operation_duration_seconds` | Npgsql |
| Mensageria | `messaging_masstransit_consume_ea_total`, `..._consume_errors_ea_total`, `..._outbox_delivery_ea_total` | MassTransit |
| Filas | `rabbitmq_queue_messages_ready`, `..._unacked`, `..._consumers`, `..._published_total` | plugin `rabbitmq_prometheus` |
| Resiliência | `resilience_polly_strategy_events_total{event_name="OnRetry"}` | Polly |
| Runtime | `dotnet_process_cpu_time_seconds_total`, `dotnet_process_memory_working_set_bytes`, GC, thread pool | runtime do .NET |
| Negócio | `microcommerce_orders_created_total`, `..._orders_rejected_total{reason}`, `..._notifications_failed_total`, `..._notifications_processing_duration_seconds` | código dos serviços |

**Cardinalidade.** Cada combinação de labels vira uma série temporal no Prometheus. Um label com o ID do pedido
criaria uma série por pedido e derrubaria o Prometheus com o tempo. Por isso os labels das métricas próprias têm
valores de um conjunto fixo e pequeno (`reason` com três valores, `outcome` com dois). IDs ficam onde servem para
busca: nos spans e nos logs.

**Contadores que nascem no primeiro evento.** Um contador só existe depois do primeiro incremento. Os dashboards
usam `or vector(0)` para mostrar 0, não "No data", antes disso: "zero falhas" é informação.

## Logs

Logs estruturados guardam a mensagem e os campos separados (`OrderId`, `EventId`...), em vez de só texto.

- **Envio**: o provider do OpenTelemetry sobre `ILogger` manda cada log por OTLP. Escopos (`BeginScope`) viram
  atributos. **TraceId e SpanId** vêm do span ativo: é isso que liga um log ao trace em que foi escrito.
- **No Loki**: só `service_name` (e a instância) viram labels indexados. TraceId, SpanId, `CorrelationId`,
  `OrderId`, `EventId` e os dados da exceção (`exception_type`, `exception_message`, `exception_stacktrace`) ficam
  como *structured metadata*: pesquisáveis, sem criar streams novos (o equivalente, no Loki, ao cuidado com
  cardinalidade das métricas).
- **Dados sensíveis**: não há senhas nem tokens nos logs; o e-mail do cliente não aparece no Order e é mascarado
  no Notification (`a***@exemplo.com`).
- **Ruído**: os logs de infraestrutura do ASP.NET Core e do Polly ficam a partir de `Warning` (sem uma linha por
  requisição ou por tentativa bem-sucedida); o que vai para o Loki são os eventos da aplicação e os problemas.

Exemplos de consulta (LogQL):

| Objetivo | Consulta |
|---|---|
| Todos os logs de um serviço | `{service_name="order-service"}` |
| Tudo de uma requisição, em todos os serviços | `{service_name=~".+"} \| trace_id="<trace-id>"` |
| Avisos e erros | `{service_name=~".+"} \| severity_text=~"Warning\|Error"` |
| Logs com exceção | `{service_name="notification-service"} \| exception_type!=""` |
| Pelo identificador de negócio | `{service_name=~".+"} \| CorrelationId="<correlation-id>"` |

## Correlation ID

O `X-Correlation-Id` é o identificador **de negócio** da requisição, e convive com o TraceId:

| | TraceId | Correlation ID |
|---|---|---|
| Quem cria | OpenTelemetry, a cada requisição | o cliente, ou o gateway se o cliente não mandar |
| Onde vive | headers `traceparent` e mensagens; spans e logs | header `X-Correlation-Id`, evento `OrderCreated`, atributo dos spans (`correlation.id`) e dos logs |
| Serve para | ligar os sinais técnicos de uma operação | o cliente informar um ID que ele conhece ("meu pedido falhou, o ID é X") |

O gateway devolve o `X-Correlation-Id` na resposta. Com ele, o suporte encontra o trace (`{ span.correlation.id = "X" }`)
e, a partir do trace, todos os logs.

## Health checks

Cada serviço expõe três endpoints, com perguntas diferentes:

| Endpoint | Pergunta | O que consulta |
|---|---|---|
| `/health/live` | O processo responde? | nada (só confirma que está vivo) |
| `/health/ready` | Consegue cumprir sua função agora? | só as dependências essenciais; Degraded conta como **não pronto** (503) |
| `/health` | Visão geral | todos os checks; os não essenciais falham como Degraded |

| Serviço | Readiness depende de | Fora da readiness |
|---|---|---|
| Catalog | PostgreSQL | — |
| Order | PostgreSQL | RabbitMQ (pedidos seguem pelo outbox) e eventos represados no outbox |
| Notification | RabbitMQ | — |
| Gateway | — | — |

As respostas trazem só o status (`Healthy`, `Degraded`, `Unhealthy`), sem detalhes internos. Os endpoints de saúde
ficam fora dos traces e das métricas HTTP, para não distorcer taxa e latência.

**Saúde nos dashboards.** O Collector chama o `/health/ready` de cada serviço a cada 15 s (receiver `httpcheck`,
timeout de 5 s). O painel usa o menor valor entre as séries da URL, para que a falha prevaleça: um serviço parado
aparece **FORA** em ~10 s e volta a **NO AR** em ~20 s.

## OpenTelemetry Collector

O Collector é o intermediário entre os serviços e os backends:

```text
receivers                processors                      exporters
  otlp (gRPC 4317) ──┐                                   ┌─► prometheus (:8889, coletado pelo Prometheus)
  httpcheck ─────────┼─► memory_limiter ─► batch ──────┼─► otlphttp/loki
                     │                                   └─► otlp/tempo
```

- **Por que não exportar direto dos serviços?** Os serviços ficam simples (um destino só, OTLP); o roteamento, os
  lotes e os limites ficam num lugar; e trocar um backend não exige deploy dos serviços.
- **`memory_limiter`** recusa dados antes de o Collector estourar o limite de memória do container; **`batch`**
  agrupa envios.
- **`metric_expiration: 30s`** no exportador Prometheus: uma métrica que não é atualizada há 30 s deixa de ser
  exposta (o padrão é 5 min, o que mantinha um serviço parado como "no ar").
- **Métricas do próprio Collector** (`:8888`) também são coletadas pelo Prometheus: dados recebidos, recusados e
  exportados.

A configuração está em [`observability/otel-collector/config.yaml`](../observability/otel-collector/config.yaml).
