# Decisões arquiteturais

Registro curto de cada decisão relevante do MicroCommerce Lite: o contexto, a escolha, as alternativas
descartadas e as consequências. As limitações conhecidas estão listadas de propósito; elas fazem parte do
desenho de um laboratório pequeno.

## 1. Um banco por serviço, num único servidor PostgreSQL

**Contexto.** Catalog e Order guardam dados; o enunciado exige que nenhum serviço acesse o banco de outro.

**Decisão.** Um container PostgreSQL com dois bancos (`microcommerce_catalog` e `microcommerce_order`).
Cada serviço recebe só a própria connection string e tem as próprias migrations.

**Alternativas.** Um servidor por serviço (isolamento físico maior, mais memória e containers para um
ambiente local); schemas separados num banco só (isolamento fraco: uma query entre schemas seria fácil).

**Consequências.** `order_items.product_id` não tem chave estrangeira: o produto vive em outro banco. A
integridade entre serviços é garantida pela validação via HTTP no momento do pedido.

## 2. Clean Architecture pragmática: um projeto por serviço

**Decisão.** Cada serviço é um único projeto com pastas `Domain`, `Application`, `Infrastructure` e `Api`.
A dependência aponta para dentro: o domínio não conhece EF Core nem HTTP; a aplicação depende de
interfaces (`IProductRepository`, `ICatalogClient`, `IIntegrationEventPublisher`) implementadas na infraestrutura.

**Alternativas.** Quatro projetos por serviço. Garante as fronteiras pelo compilador, mas para serviços
deste tamanho seria cerimônia sem ganho proporcional.

**Consequências.** As fronteiras dependem de disciplina (e de revisão), não do compilador.

## 3. Entidades com invariantes, DTOs na borda

**Decisão.** `Product` e `Order` protegem as próprias regras (preço positivo, estoque não negativo,
pedido com itens, cancelamento único) e lançam `DomainException`. A API só recebe e devolve records de
request/response; entidades nunca são serializadas.

**Consequências.** A validação existe em duas camadas: DataAnnotations para o formato (400 com
`ValidationProblemDetails`) e o domínio para as regras (400 com `ProblemDetails`).

## 4. Comunicação síncrona Order → Catalog com resiliência

**Contexto.** Para aceitar um pedido, o Order precisa saber se o produto existe, o preço e o estoque.

**Decisão.** HTTP com client tipado (`IHttpClientFactory`) e `AddStandardResilienceHandler`: retry com
backoff exponencial, timeout de 3 s por tentativa e 10 s no total, circuit breaker. O preço vem sempre do
Catalog e é gravado no item do pedido (snapshot).

**Erros distintos para o cliente:** produto inexistente ou estoque insuficiente → **422** com todos os
problemas de uma vez; Catalog fora do ar → **503**.

**Alternativas.** Manter uma cópia local do catálogo no Order, alimentada por eventos. Remove a dependência
em tempo de requisição, mas traz consistência eventual de preço e estoque, o que é mais complexo do que o
laboratório precisa.

**Consequências.** O Order depende do Catalog estar no ar para criar pedidos. São duas chamadas por item
(produto e disponibilidade); para pedidos grandes, o próximo passo seria um endpoint de consulta em lote.

## 5. Sem reserva de estoque

**Decisão.** O Order consulta a disponibilidade, mas não baixa o estoque do Catalog.

**Por quê.** Baixar o estoque de forma consistente entre dois serviços exige reserva com compensação
(Saga), que está fora do escopo.

**Consequências.** Dois pedidos simultâneos podem passar pela mesma unidade de estoque. É a limitação mais
importante do projeto e está documentada no README.

## 6. Transactional Outbox para publicar `OrderCreated`

**Contexto.** Gravar o pedido e publicar no RabbitMQ são operações em sistemas diferentes (*dual write*).
Publicar depois do commit pode perder o evento se o broker falhar; publicar antes pode emitir evento de um
pedido que não foi gravado.

**Decisão.** Outbox do MassTransit sobre EF Core (`AddEntityFrameworkOutbox` + `UseBusOutbox`). A
mensagem é gravada em `OutboxMessage` na mesma transação do pedido, e um serviço em background a entrega
ao RabbitMQ.

**Consequências.**
- Com o RabbitMQ fora do ar, pedidos continuam sendo aceitos e os eventos são entregues quando ele volta
  (validado no ambiente real).
- A garantia é **pelo menos uma vez**, o que obriga o consumidor a ser idempotente.
- O broker fica fora da readiness do Order; eventos represados aparecem como Degraded no `/health` geral
  (ver decisão 12).

## 7. Consumidor idempotente, com retry e fila de erro

**Decisão.** O Notification registra o `EventId` antes de processar e ignora repetições. Em caso de falha,
libera a reserva e relança a exceção para a política de retry (500 ms, 1 s, 2 s). Esgotadas as tentativas,
o MassTransit publica `Fault<OrderCreated>` e move a mensagem para `notification-order-created_error`.

**Limitação.** Sem banco nesta versão, o registro de eventos é em memória: vale por instância e se perde
num restart. Com várias réplicas, o caminho é o inbox do MassTransit sobre um banco do próprio serviço.

## 8. Contratos de evento compartilhados, sem regra de negócio

**Decisão.** `BuildingBlocks/Contracts` contém apenas records de eventos, sem dependências (nem do
MassTransit). Só quem publica ou consome o evento referencia o projeto; o Catalog não o conhece.

**Versionamento.** `OrderCreated` carrega `Version = 1`. Mudanças compatíveis só adicionam campos opcionais;
mudanças incompatíveis viram um novo contrato publicado em paralelo até os consumidores migrarem.

## 9. CorrelationId de ponta a ponta

**Decisão.** O gateway garante um `X-Correlation-Id` (repassa o do cliente ou gera um). O Order o coloca no
escopo de log e no evento; o Notification abre um escopo com `CorrelationId`, `EventId` e `OrderId`. Uma
busca pelo identificador encontra a requisição nos logs dos serviços.

**Complemento.** O rastreio entre serviços passou a ser feito pelo OpenTelemetry (decisão 13), que propaga o
contexto W3C Trace Context em todos os trechos, inclusive Order → Catalog. O `X-Correlation-Id` continua como
identificador de negócio da requisição: vai no evento e vira atributo dos spans e dos logs.

## 10. API Gateway sem regra de negócio

**Decisão.** YARP com rotas e clusters em configuração. Os caminhos públicos são os mesmos dos serviços
(`/api/products/**`, `/api/orders/**`), sem reescrita. O gateway centraliza CORS e correlação e preserva o
`Host` original, para que o header `Location` aponte para o endereço público.

**Sem health check ativo dos destinos.** Cada cluster tem um único destino, então tirá-lo de rotação não
traria alternativa: o cliente receberia 503 do gateway em vez da resposta do próprio serviço. Com várias
réplicas, o health check ativo apontaria para `/health/ready`, que já não depende do broker no Order.

## 11. Estratégia de testes

| Nível | Ferramenta | O que garante |
|---|---|---|
| Domínio | xUnit puro | Invariantes das entidades |
| Aplicação | Dublês escritos à mão (repositório, catálogo, publicador) | Casos de uso sem I/O |
| Infraestrutura HTTP | `HttpMessageHandler` falso | Tradução de 404, 5xx e falhas de rede |
| API | `WebApplicationFactory` + SQLite | Pipeline real: rotas, validação, ProblemDetails, EF |
| Mensageria | `AddMassTransitTestHarness` | Outbox → entrega → consumo, retry, `Fault`, idempotência |
| Gateway | YARP com a camada HTTP substituída | Roteamento, Host, CORS, 404 e 502 |

Os testes não dependem de Docker. O que eles não cobrem (migrations do PostgreSQL e entrega pelo RabbitMQ
real) foi validado subindo o ambiente com Docker Compose.

Dois detalhes que custaram investigação e valem conhecer:
- O `AddMassTransitTestHarness` **substitui** a configuração do bus; o outbox precisa ser declarado de novo
  na configuração do harness.
- O outbox entrega a mensagem como *send* para o exchange, e não como *publish*; para verificar o
  conteúdo, o teste usa um consumidor de prova.

## 12. Health checks: liveness, readiness e visão geral

**Contexto.** Um único `/health` misturava duas perguntas. Com o RabbitMQ fora, o Order ficava `unhealthy`
mesmo aceitando pedidos pelo outbox, e um orquestrador poderia reiniciá-lo ou tirá-lo de rotação sem motivo.

**Decisão.** Três endpoints em cada serviço:
- `/health/live`: nenhum check; só confirma que o processo responde.
- `/health/ready`: apenas checks com a tag `ready`, as dependências sem as quais o serviço não cumpre sua
  função. **Degraded conta como não pronto (503)**; o padrão do ASP.NET seria 200.
- `/health`: todos os checks; os não essenciais falham como Degraded.

| Serviço | Readiness | Fora da readiness |
|---|---|---|
| Catalog | PostgreSQL | — |
| Order | PostgreSQL | RabbitMQ e eventos represados no outbox |
| Notification | RabbitMQ | — |

O Docker Compose usa `/health/ready`.

**O sinal de entrega do Order.** O check do MassTransit avalia endpoints de recebimento, e o Order não tem
nenhum (só publica, pelo outbox). Com o broker fora, ele continuava Healthy. O sinal real é o
`OutboxBacklogHealthCheck`: mensagens gravadas há mais de 30 s e ainda na tabela `OutboxMessage` deixam o
`/health` geral Degraded. Ele detecta qualquer falha de entrega, não só a queda do broker.

**Dois detalhes do MassTransit que os testes pegaram:**
- Remover a tag `ready` de `ConfigureHealthCheckOptions` não basta: com a lista vazia, o MassTransit
  aplica as tags padrão (`ready` incluída). A lista é definida por completo.
- O check do MassTransit reporta a perda do broker como Degraded; sem mapear Degraded para 503 na
  readiness, o Notification continuaria `healthy` sem conseguir consumir nada.

**Validado no ambiente real** com o RabbitMQ parado: o Order seguiu `healthy` e aceitando pedidos, o
Notification foi a `unhealthy`, e com o broker de volta os eventos represados foram entregues e consumidos.

## 13. Observabilidade com OpenTelemetry e a stack do Grafana

**Contexto.** Com quatro processos e uma fila no caminho de um pedido, logs isolados por serviço não bastam
para responder "onde está a lentidão?" ou "por que este pedido não foi notificado?".

**Decisão.**
- **OpenTelemetry nos serviços**, exportando traces, métricas e logs por OTLP para um **Collector**. Os serviços
  não conhecem os backends: trocar Tempo, Loki ou Prometheus muda só a configuração do Collector.
- **Instrumentação automática primeiro**: ASP.NET Core, HttpClient (inclusive o encaminhamento do YARP), Npgsql e
  MassTransit (fontes nativas, sem pacote extra). Spans próprios só onde a biblioteca não enxerga a operação de
  negócio: `order.create`, `catalog.validate-items`, `notification.process`. Publicação e consumo usam os spans
  do MassTransit, sem duplicar.
- **Métricas de negócio** com `System.Diagnostics.Metrics` e `IMeterFactory`, com labels de conjunto fixo
  (`reason`, `outcome`): IDs ficam nos spans e logs, nunca em labels de métricas.
- **Backends**: Prometheus (coleta o Collector e o plugin `rabbitmq_prometheus`), Loki 3 (OTLP nativo; IDs
  como *structured metadata*, sem virar label) e Tempo 3 (modo monolítico, sem Kafka). Grafana com data sources
  e dashboards provisionados por arquivo, ligados entre si (trace ↔ logs, trace → métricas).
- **`BuildingBlocks/Observability`**: a configuração comum do OpenTelemetry fica num projeto compartilhado. A
  regra de não compartilhar bibliotecas vale para **regra de negócio**; observabilidade é infraestrutura
  transversal, como o *ServiceDefaults* do .NET Aspire. Cada serviço declara só o que é dele.
- **Sem Serilog**: o provider do OpenTelemetry sobre `ILogger` já entrega logs estruturados com TraceId, SpanId e
  escopos; um segundo pipeline de logs não traria ganho aqui.

**Filtros que evitam ruído**, todos descobertos na validação com dados reais:
- Health checks ficam fora dos traces e das métricas HTTP (rodam a cada poucos segundos).
- Spans do Npgsql sem operação pai são descartados: o polling do outbox geraria um trace por segundo.
- O Polly só loga em `Warning`: tentativas bem-sucedidas não vão para o Loki.

**Dados pessoais.** O e-mail do cliente saiu dos logs do Order e aparece mascarado no Notification
(`a***@exemplo.com`).

**Consequências.**
- Um trace atravessa gateway, Order, Catalog, outbox, RabbitMQ e Notification, inclusive quando a entrega do
  evento é adiada por uma queda do broker (o contexto fica guardado com a mensagem no outbox).
- A stack adiciona cinco containers (~1 GB de RAM no total do ambiente).
- O painel de saúde depende do `httpcheck` do Collector: com `metric_expiration` de 30 s e timeout de 5 s, a
  falha aparece em ~10 s e a recuperação em ~20 s. Os detalhes e os resultados dos cenários estão em
  [`observability.md`](observability.md) e [`observability-scenarios.md`](observability-scenarios.md).

## Próximos passos (fora do escopo atual)

- Reserva de estoque com Saga (state machine do MassTransit) e evento `OrderCancelled`.
- Inbox do MassTransit com banco próprio no Notification, para idempotência entre réplicas.
- Alertas no Grafana (ex.: mensagens na fila de erro, taxa de 5xx, readiness fora) e SLOs por serviço.
- Métricas de span geradas pelo Tempo (*metrics generator*), para o mapa de serviços.
- Autenticação no gateway (JWT) e rate limiting.
- Testes de integração com Testcontainers (PostgreSQL e RabbitMQ reais) no CI.
