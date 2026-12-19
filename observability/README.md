# Observabilidade do MicroCommerce: guia de operação

Como subir, consultar e investigar o ambiente com métricas, logs e traces. Os conceitos e as decisões estão em
[`docs/observability.md`](../docs/observability.md); os resultados dos cenários de falha, em
[`docs/observability-scenarios.md`](../docs/observability-scenarios.md).

## Objetivo

Responder, sem alterar código:

- Os serviços estão no ar e prontos? Quantas requisições, com que latência e quantos erros?
- Por onde passou um pedido, e quanto tempo levou em cada serviço, no banco e na fila?
- Por que um pedido falhou ou não foi notificado? Qual serviço é responsável por uma lentidão?

## Arquitetura

```text
 api-gateway ┐
 catalog     ├─ OTLP (traces, métricas, logs) ─► OpenTelemetry Collector ─┬─► Prometheus (métricas)
 order       │                                       │                    ├─► Loki       (logs)
 notification┘                                       │                    └─► Tempo      (traces)
                                                     └─ httpcheck: /health/ready de cada serviço
 RabbitMQ ── plugin rabbitmq_prometheus ──────────────────────────────────────► Prometheus

 Grafana ──► Prometheus, Loki, Tempo   (data sources e dashboards provisionados)
```

## Componentes e portas

| Componente | Imagem | No host | Só na rede interna | Configuração |
|---|---|---|---|---|
| Grafana | `grafana/grafana:13.3.2` | **3000** | — | [`grafana/`](grafana) |
| Prometheus | `prom/prometheus:v3.16.0` | **9090** | — | [`prometheus/prometheus.yml`](prometheus/prometheus.yml) |
| OpenTelemetry Collector | `otel/opentelemetry-collector-contrib:0.166.0` | 4317, 4318 (só `127.0.0.1`) | 8888, 8889 | [`otel-collector/config.yaml`](otel-collector/config.yaml) |
| Loki | `grafana/loki:3.7.11` | — | 3100 | [`loki/config.yaml`](loki/config.yaml) |
| Tempo | `grafana/tempo:3.1.1` | — | 3200, 4317 | [`tempo/config.yaml`](tempo/config.yaml) |
| Toxiproxy (opcional) | `ghcr.io/shopify/toxiproxy:2.13.0` | 8474 (só `127.0.0.1`) | 8666, 5434 | [`chaos/toxiproxy.json`](chaos/toxiproxy.json) |

- O OTLP fica publicado só no `127.0.0.1` para que serviços rodando com `dotnet run` também enviem telemetria.
- Loki, Tempo e as portas internas do Collector não são publicados: o Grafana fala com eles pela rede interna.
- Retenção: 48 h para logs e traces, 7 dias para métricas. Os dados ficam nos volumes `microcommerce-*-data`.
- Envio de estatísticas de uso para a Grafana Labs desligado em Grafana, Loki e Tempo.

## Como iniciar

Na raiz do repositório:

```bash
docker compose up -d --build --wait
```

A stack de observabilidade sobe junto com os serviços. Acesse **http://localhost:3000** (usuário `admin`, senha
`microcommerce`, configuráveis no `.env`). Os dashboards estão em **Dashboards → MicroCommerce**.

Para gerar dados, use os exemplos de [`ApiGateway.http`](../src/ApiGateway/ApiGateway.http) ou os `curl` do
[README principal](../README.md#exemplos-de-requisições). As métricas chegam ao Prometheus em até ~30 s (os
serviços exportam a cada 15 s e o Prometheus coleta a cada 15 s); traces e logs, em poucos segundos.

Desligar: `docker compose down` (mantém os dados) ou `docker compose down -v` (apaga tudo).

## Dashboards

| Dashboard | Para quê |
|---|---|
| **MicroCommerce Overview** | Visão geral: saúde dos serviços (readiness) e da stack, requisições por minuto, latência média, taxa de 5xx, respostas 4xx/5xx, CPU, memória, pedidos criados/recusados/cancelados, notificações |
| **MicroCommerce Services Performance** | Por serviço (filtro no topo): disponibilidade, requisições por rota, latência p50/p95/p99, erros por status, chamadas HTTP de saída (latência e erros), latência do banco, eventos do Polly, CPU, memória, threads, GC |
| **MicroCommerce RabbitMQ Monitoring** | Mensagens prontas e não confirmadas por fila, taxas de publicação e consumo, consumidores, reentregas, **mensagens em filas de erro**, publicação pelo outbox, consumo e falhas por tipo de exceção, tempo de processamento das notificações |
| **MicroCommerce Distributed Tracing** | Traces recentes, lentos (> 500 ms), com erro e de criação de pedido; trace completo por ID com os spans; logs do trace; avisos e erros de todos os serviços |

Os dashboards são arquivos versionados em [`grafana/dashboards`](grafana/dashboards). Dá para mexer neles na
interface ("Make editable") para experimentar, mas não para salvar: a fonte da verdade é o repositório.

## Como visualizar logs

**Grafana → Explore → Loki.** Exemplos:

| Objetivo | Consulta |
|---|---|
| Logs de um serviço | `{service_name="order-service"}` |
| Tudo de uma requisição | `{service_name=~".+"} \| trace_id="<trace-id>"` |
| Pelo identificador de negócio | `{service_name=~".+"} \| CorrelationId="<correlation-id>"` |
| Avisos e erros | `{service_name=~".+"} \| severity_text=~"Warning\|Error"` |
| Logs com exceção | `{service_name="notification-service"} \| exception_type!=""` |

Ao abrir um log, o campo **TraceID** tem o link **Ver trace no Tempo**.

Sem o Grafana, os logs também saem no console de cada container:
`docker compose logs -f order-service notification-service`.

## Como consultar traces

**Grafana → Explore → Tempo → TraceQL**, ou o dashboard *Distributed Tracing*.

| Objetivo | TraceQL |
|---|---|
| Por pedido | `{ span.order.id = "<order-id>" }` |
| Pelo `X-Correlation-Id` devolvido na resposta | `{ span.correlation.id = "<correlation-id>" }` |
| Requisições lentas | `{ trace:duration > 500ms }` |
| Com erro | `{ status = error }` |
| Falhas no consumo de eventos | `{ resource.service.name = "notification-service" && status = error }` |

Em cada span há links para **os logs do mesmo trace e serviço** (Loki) e para **as métricas HTTP do serviço**
(Prometheus). No dashboard *Distributed Tracing*, cole o Trace ID no campo do topo: ele tem 32 caracteres
hexadecimais, e a busca do Tempo pode omitir zeros à esquerda (complete-os).

## Como simular falhas

Os resultados de cada cenário estão em [`docs/observability-scenarios.md`](../docs/observability-scenarios.md).

| Cenário | Como provocar | Onde observar |
|---|---|---|
| Catalog fora | `docker compose stop catalog-service` | *Overview* (readiness, 4xx/5xx); trace do pedido com as tentativas; `reason="catalog_unavailable"` |
| RabbitMQ fora | `docker compose stop rabbitmq` | outbox retém o evento; *Overview* (Notification FORA); trace com as tentativas do outbox |
| Notification fora | `docker compose stop notification-service` | *RabbitMQ Monitoring* (mensagens prontas, 0 consumidores) |
| Lentidão | arquivo de experimentos com Toxiproxy (abaixo) | *Distributed Tracing* (cliente x servidor); *Services Performance* (p95) |
| Mensagem envenenada | publicar um `OrderCreated` inválido pelo painel do RabbitMQ | *RabbitMQ Monitoring* (fila de erro, falhas por exceção) |

Para religar um serviço: `docker compose up -d <serviço>`.

### Lentidão com Toxiproxy

```bash
docker compose -f docker-compose.yml -f docker-compose.chaos.yml up -d
```

O Toxiproxy fica entre Order e Catalog (proxy `catalog-http`) e entre Catalog e PostgreSQL (proxy
`catalog-postgres`). Sem toxics ativos, ele só repassa o tráfego. A API de controle recusa requisições com
User-Agent de navegador; o `curl` funciona:

```bash
# +1500 ms entre Order e Catalog
curl -X POST http://127.0.0.1:8474/proxies/catalog-http/toxics -H "Content-Type: application/json" \
  -d '{"name":"lentidao","type":"latency","stream":"downstream","attributes":{"latency":1500}}'

# remover
curl -X DELETE http://127.0.0.1:8474/proxies/catalog-http/toxics/lentidao
```

Voltar ao ambiente normal: `docker compose up -d --remove-orphans`.

### Fila de erro

Mensagens que esgotam as tentativas de consumo vão para `notification-order-created_error`, e o painel
"Mensagens em filas de erro" fica vermelho. No painel do RabbitMQ (http://localhost:15672), a fila mostra as
mensagens com os headers da exceção. Depois de corrigir a causa, mova-as de volta para a fila principal (plugin
*shovel* ou reenvio manual) ou descarte-as com **Purge Messages**.

## Solução de problemas

| Sintoma | Causa provável | O que fazer |
|---|---|---|
| Painéis sem os dados mais recentes, ou com "No data" em ações de agora há pouco | Relógio do computador atrasado em relação ao Docker (comum no WSL depois de suspender a máquina): o Grafana usa a hora do navegador | Sincronize o relógio do sistema; para conferir já, amplie a janela de tempo (ex.: "now-30m" até "now+10m") |
| Métrica nova ainda não aparece | Exportação a cada 15 s + coleta a cada 15 s | Aguarde ~30 s |
| Contador de falhas, cancelamentos ou duplicatas em 0 | Os contadores nascem no primeiro evento | Esperado até o primeiro evento |
| Serviço aparece FORA logo depois de religado | O painel de saúde é conservador (a falha prevalece) | Volta a NO AR em ~20 s |
| "Logs do trace selecionado" vazio ao abrir o dashboard por um link | O painel consultou antes de a variável estar pronta | Clique em **Refresh** |
| Um alvo do Prometheus com `up = 0` | Container parado ou reiniciando | `docker compose ps` e `docker compose logs <serviço>` |

## Recursos

Com o ambiente completo ocioso, o consumo é de ~1,1 GB de RAM e CPU próxima de zero. A stack de observabilidade
tem limites de memória no Compose (Grafana 768 MiB; Prometheus, Loki e Tempo 512 MiB; Collector 256 MiB).
