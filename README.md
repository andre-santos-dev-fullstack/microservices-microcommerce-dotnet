# MicroCommerce Lite

Laboratório de **arquitetura de microserviços com .NET 10**: três serviços independentes atrás de um API
Gateway, comunicação síncrona (HTTP) e assíncrona (RabbitMQ), cada serviço dono dos seus dados. O ambiente
completo sobe com um comando.

> Projeto educacional, feito para estudar e demonstrar conceitos em entrevistas técnicas. Não é um produto
> comercial. As decisões e limitações estão registradas em
> [`docs/decisoes-arquiteturais.md`](docs/decisoes-arquiteturais.md).

## Objetivo educacional

Mostrar, num escopo pequeno e executável localmente:

- Decomposição em serviços com responsabilidades e bancos próprios (*database per service*).
- Comunicação síncrona via HTTP com resiliência e assíncrona via eventos de integração.
- Publicação confiável de eventos com **Transactional Outbox** e consumo **idempotente**.
- API Gateway como ponto único de entrada, sem regra de negócio.
- **Observabilidade** com OpenTelemetry: traces distribuídos, métricas e logs correlacionados, em Grafana.
- Ambiente completo com Docker Compose e testes automatizados com xUnit.

## Tecnologias

| Área | Tecnologia |
|---|---|
| Plataforma | C# / .NET 10, ASP.NET Core Web API |
| Persistência | Entity Framework Core 10 + PostgreSQL 17 (Npgsql) |
| Mensageria | RabbitMQ 4.1 + MassTransit 8 (com outbox transacional sobre EF Core) |
| HTTP entre serviços | `IHttpClientFactory` + `Microsoft.Extensions.Http.Resilience` |
| Gateway | YARP |
| Documentação de API | Swagger / OpenAPI (Swashbuckle) |
| Observabilidade | OpenTelemetry 1.22 (SDK .NET e Collector), Prometheus, Grafana, Loki, Tempo |
| Infraestrutura | Docker, Docker Compose |
| Testes | xUnit, `WebApplicationFactory`, SQLite, MassTransit Test Harness, `MetricCollector` |

As versões dos pacotes NuGet ficam centralizadas em [`Directory.Packages.props`](Directory.Packages.props)
(Central Package Management). O MassTransit está na linha 8.x, a última com licença Apache 2.0.

## Arquitetura

```mermaid
flowchart LR
    client([Cliente HTTP])

    subgraph gateway[API Gateway - YARP]
        gw[ApiGateway]
    end

    subgraph catalog[Catalog Service]
        cat[CatalogService API]
        catdb[(microcommerce_catalog)]
    end

    subgraph order[Order Service]
        ord[OrderService API]
        orddb[(microcommerce_order<br/>+ outbox)]
    end

    subgraph notification[Notification Service]
        noti[NotificationService]
    end

    mq{{RabbitMQ}}

    client --> gw
    gw -->|/api/products/**| cat
    gw -->|/api/orders/**| ord
    cat --> catdb
    ord --> orddb
    ord -->|HTTP: produto, preço, estoque| cat
    ord -->|publica OrderCreated| mq
    mq -->|consome OrderCreated| noti
```

| Serviço | Responsabilidade | Dados |
|---|---|---|
| **API Gateway** | Ponto único de entrada. Roteia para Catalog e Order, centraliza CORS e garante um `X-Correlation-Id`. Sem regra de negócio. | — |
| **Catalog Service** | CRUD de produtos, consulta de disponibilidade e atualização de estoque. | `microcommerce_catalog` |
| **Order Service** | Cria, consulta e cancela pedidos. Valida produtos, preços e estoque no Catalog via HTTP e publica `OrderCreated`. | `microcommerce_order` |
| **Notification Service** | Consome `OrderCreated` de forma idempotente, simula o envio de e-mail e registra a notificação. | Sem banco nesta versão |

**Regras arquiteturais**

- Cada serviço é dono dos seus dados; nenhum serviço acessa o banco de outro.
- Entidades de domínio não são compartilhadas: HTTP usa DTOs, mensageria usa contratos de evento.
- [`BuildingBlocks/Contracts`](src/BuildingBlocks/Contracts) contém **apenas** contratos de eventos, sem
  regra de negócio e sem dependências. Só Order (publica) e Notification (consome) o referenciam.
- Clean Architecture pragmática: cada serviço é um projeto com pastas `Domain`, `Application`,
  `Infrastructure` e `Api`, e as dependências apontam para o domínio.

## Fluxo de comunicação

### Criação de pedido (síncrono)

```mermaid
sequenceDiagram
    participant C as Cliente
    participant G as API Gateway
    participant O as Order Service
    participant K as Catalog Service
    participant DB as microcommerce_order

    C->>G: POST /api/orders
    G->>O: encaminha (+ X-Correlation-Id)
    loop para cada produto do pedido
        O->>K: GET /api/products/{id}
        K-->>O: 200 (nome, preço) ou 404
        O->>K: GET /api/products/{id}/availability?quantity=n
        K-->>O: 200 (isAvailable)
    end
    alt todos os itens válidos
        O->>DB: grava pedido + OrderCreated no outbox (uma transação)
        O-->>C: 201 Created
    else produto inexistente ou estoque insuficiente
        O-->>C: 422 com a lista de problemas
    else Catalog indisponível
        O-->>C: 503
    end
```

### Notificação (assíncrono)

```mermaid
sequenceDiagram
    participant O as Order Service
    participant DB as microcommerce_order
    participant MQ as RabbitMQ
    participant N as Notification Service

    loop entrega do outbox (background)
        O->>DB: lê mensagens pendentes
        O->>MQ: publica OrderCreated
        O->>DB: remove do outbox
    end
    MQ->>N: fila notification-order-created
    N->>N: EventId já processado? ignora
    N->>N: simula o e-mail e registra a notificação
```

O evento [`OrderCreated`](src/BuildingBlocks/Contracts/Orders/OrderCreated.cs) contém `EventId`,
`OrderId`, `CustomerEmail`, `OrderDate`, `TotalAmount`, `CorrelationId` e `Version`.

## Observabilidade

Os quatro projetos enviam traces, métricas e logs por OpenTelemetry a um Collector, que encaminha cada sinal ao
seu backend. Tudo é visto no Grafana, com os sinais ligados entre si: de um trace para os logs dele, de um log
para o trace.

```mermaid
flowchart LR
    subgraph apps[Serviços .NET]
        gw[api-gateway]
        cat[catalog-service]
        ord[order-service]
        noti[notification-service]
    end
    col[OpenTelemetry Collector]
    prom[(Prometheus)]
    loki[(Loki)]
    tempo[(Tempo)]
    graf[Grafana]
    mq{{RabbitMQ}}

    apps -->|OTLP: traces, métricas, logs| col
    col -->|métricas| prom
    col -->|logs| loki
    col -->|traces| tempo
    col -.->|httpcheck /health/ready| apps
    prom -.->|plugin rabbitmq_prometheus| mq
    graf --> prom
    graf --> loki
    graf --> tempo
```

- **Um trace atravessa os quatro serviços**: gateway → Order → Catalog (HTTP) → outbox → RabbitMQ → Notification,
  com spans de negócio (`order.create`, `catalog.validate-items`, `notification.process`). O contexto W3C
  Trace Context viaja nos headers HTTP e nas mensagens.
- **Quatro dashboards** provisionados: *Overview*, *Services Performance*, *RabbitMQ Monitoring* e
  *Distributed Tracing*.
- **Métricas de negócio** com labels de baixa cardinalidade (pedidos criados, recusados por motivo,
  notificações, falhas) ao lado das métricas de HTTP, banco, mensageria, resiliência e runtime.
- **Cenários validados**: pedido com sucesso, Catalog fora, RabbitMQ fora, Notification fora, lentidão e
  mensagem envenenada.

| Documento | Conteúdo |
|---|---|
| [`observability/README.md`](observability/README.md) | Guia de operação: portas, como iniciar, dashboards, consultas de logs e traces, simulação de falhas |
| [`docs/observability.md`](docs/observability.md) | Conceitos e decisões: logs, métricas, traces, propagação de contexto, CorrelationId, health checks, Collector |
| [`docs/observability-scenarios.md`](docs/observability-scenarios.md) | Resultados dos cenários de falha e lentidão |

## Como executar

Pré-requisito: [Docker](https://docs.docker.com/get-docker/) com Docker Compose v2.

```bash
docker compose up -d --build
```

O Compose sobe PostgreSQL, RabbitMQ, os três serviços e o gateway, nessa ordem, além da stack de
observabilidade (Collector, Prometheus, Loki, Tempo e Grafana): cada container só inicia
quando as dependências estão prontas (`/health/ready` nos serviços .NET), e as migrations são aplicadas na
inicialização. Para
liberar o terminal só quando tudo estiver saudável, use `docker compose up -d --build --wait`.

| Endereço | O que é |
|---|---|
| http://localhost:5000 | **API Gateway: ponto de entrada** |
| http://localhost:5001/swagger | Swagger do Catalog Service |
| http://localhost:5002/swagger | Swagger do Order Service |
| http://localhost:5003/api/notifications | Notificações processadas (demonstração) |
| http://localhost:3000 | **Grafana: dashboards, logs e traces** (usuário `admin`, senha `microcommerce`) |
| http://localhost:9090 | Prometheus (consultas e alvos de coleta) |
| http://localhost:15672 | Painel do RabbitMQ (usuário e senha `microcommerce`) |
| `localhost:5433` | PostgreSQL (usuário e senha `microcommerce`) |

Catalog, Order e Notification ficam expostos no host para Swagger e depuração; num ambiente real, só o
gateway seria publicado. O PostgreSQL usa a porta 5433 no host para não conflitar com uma instalação local.

### Logs

```bash
docker compose ps                                          # estado e saúde dos containers
docker compose logs -f                                     # todos os serviços, acompanhando
docker compose logs -f order-service notification-service
docker compose logs order-service notification-service | grep <correlation-id>
```

### Desligar

```bash
docker compose down        # remove os containers e mantém os dados (volumes)
docker compose down -v     # remove também os volumes: banco e filas zerados
```

### Configuração

Sem `.env`, valem os padrões do [`docker-compose.yml`](docker-compose.yml). Para mudar portas ou
credenciais, copie [`.env.example`](.env.example) para `.env`. Nos containers, as configurações são
sobrescritas por variáveis de ambiente (`ConnectionStrings__OrderDb`, `RabbitMQ__Host`,
`ReverseProxy__Clusters__catalog__Destinations__primary__Address` etc.), então as imagens são as mesmas em
qualquer ambiente.

- **Um PostgreSQL, dois bancos.** `microcommerce_catalog` é criado pelo container (`POSTGRES_DB`) e
  `microcommerce_order` por [`init-databases.sh`](infrastructure/postgres/init-databases.sh), na primeira
  inicialização. Cada serviço recebe só a própria connection string.
- **Rede** `microcommerce`: os serviços se encontram pelo nome (`postgres`, `rabbitmq`, `catalog-service`…).
- **Volumes** `microcommerce-postgres-data` e `microcommerce-rabbitmq-data`: os dados sobrevivem a `down`/`up`.
- **Imagens** multi-stage (SDK para compilar, `aspnet` para rodar), executando com o usuário sem privilégios `app`.
- O RabbitMQ usa o usuário `microcommerce`, porque o `guest` padrão só aceita conexões de `localhost`.

### Rodar os serviços fora do Docker

Para depurar na IDE, suba só a infraestrutura e rode os serviços com `dotnet run` (pré-requisito:
[.NET SDK 10](https://dotnet.microsoft.com/download)). Os `appsettings.json` já apontam para ela:

```bash
docker compose up -d postgres rabbitmq
dotnet run --project src/Services/CatalogService
dotnet run --project src/Services/OrderService
dotnet run --project src/Services/NotificationService
dotnet run --project src/ApiGateway
```

## Exemplos de requisições

Tudo pelo gateway. Há arquivos `.http` prontos para Visual Studio, Rider e VS Code em
[`ApiGateway.http`](src/ApiGateway/ApiGateway.http),
[`CatalogService.http`](src/Services/CatalogService/CatalogService.http) e
[`OrderService.http`](src/Services/OrderService/OrderService.http).

**1. Cadastrar um produto**

```bash
curl -s -X POST http://localhost:5000/api/products \
  -H "Content-Type: application/json" \
  -d '{"name":"Teclado mecânico","description":"ABNT2","price":349.90,"stockQuantity":10}'
```

```json
{ "id": "8eb7b39f-...", "name": "Teclado mecânico", "description": "ABNT2", "price": 349.90, "stockQuantity": 10, ... }
```

**2. Consultar a disponibilidade**

```bash
curl -s "http://localhost:5000/api/products/<id-do-produto>/availability?quantity=3"
```

```json
{ "productId": "8eb7b39f-...", "requestedQuantity": 3, "availableQuantity": 10, "isAvailable": true }
```

**3. Criar um pedido**

```bash
curl -i -X POST http://localhost:5000/api/orders \
  -H "Content-Type: application/json" \
  -d '{"customerEmail":"ana@exemplo.com","items":[{"productId":"<id-do-produto>","quantity":2}]}'
```

A resposta é `201 Created`, com `Location: http://localhost:5000/api/orders/<id>`, o header
`X-Correlation-Id` e o pedido com o preço vindo do Catalog:

```json
{ "id": "186676af-...", "customerEmail": "ana@exemplo.com", "status": "Created", "totalAmount": 699.80,
  "items": [ { "productName": "Teclado mecânico", "unitPrice": 349.90, "quantity": 2, "subtotal": 699.80 } ], ... }
```

**4. Pedido recusado** (estoque insuficiente ou produto inexistente) → `422`:

```json
{ "status": 422, "title": "Pedido recusado.", "detail": "O pedido não pode ser registrado.",
  "errors": [ "Estoque insuficiente para 'Teclado mecânico': solicitado 99, disponível 10." ] }
```

**5. Ver a notificação gerada pelo evento**

```bash
curl -s http://localhost:5003/api/notifications
```

**6. Consultar e cancelar o pedido**

```bash
curl -s http://localhost:5000/api/orders/<id-do-pedido>
curl -s -X POST http://localhost:5000/api/orders/<id-do-pedido>/cancel
```

### Endpoints

| Serviço | Método | Rota | Descrição |
|---|---|---|---|
| Catalog | `POST` | `/api/products` | Cadastra produto (201 + `Location`) |
| Catalog | `GET` | `/api/products?page=1&pageSize=20` | Lista produtos por nome (máx. 100 por página) |
| Catalog | `GET` | `/api/products/{id}` | Consulta produto |
| Catalog | `PUT` | `/api/products/{id}` | Atualiza nome, descrição e preço |
| Catalog | `DELETE` | `/api/products/{id}` | Exclui produto (204) |
| Catalog | `GET` | `/api/products/{id}/availability?quantity=n` | Informa se há estoque para a quantidade |
| Catalog | `PUT` | `/api/products/{id}/stock` | Define a quantidade em estoque |
| Order | `POST` | `/api/orders` | Cria pedido após validar os itens no Catalog (201 + `Location`) |
| Order | `GET` | `/api/orders?page=1&pageSize=20` | Lista pedidos, mais recentes primeiro |
| Order | `GET` | `/api/orders/{id}` | Consulta pedido |
| Order | `POST` | `/api/orders/{id}/cancel` | Cancela pedido |
| Notification | `GET` | `/api/notifications?count=20` | Notificações processadas (só direto na porta 5003) |

Respostas de erro seguem o padrão **ProblemDetails** (RFC 9457):

| Situação | Status |
|---|---|
| Payload inválido (formato) | 400 `ValidationProblemDetails` |
| Regra de negócio violada (ex.: estoque negativo, cancelar pedido já cancelado) | 400 |
| Recurso inexistente | 404 |
| Pedido recusado: produto inexistente ou estoque insuficiente | 422, com todos os problemas |
| Catalog fora do ar, ao criar pedido | 503 |
| Serviço fora do ar, visto pelo gateway | 502 |

## Destaques técnicos

**Transactional Outbox.** Gravar o pedido e publicar no RabbitMQ são operações em sistemas diferentes
(*dual write*). O Order publica `OrderCreated` antes do `SaveChanges`, e o outbox do MassTransit grava a
mensagem na **mesma transação** do pedido; um serviço em background a entrega depois. Com o RabbitMQ fora
do ar, pedidos continuam sendo aceitos e os eventos saem quando ele volta.

**Consumidor idempotente.** A entrega é *pelo menos uma vez*, então o Notification registra o `EventId` e
ignora repetições. Falhas têm 3 novas tentativas (500 ms, 1 s, 2 s); esgotadas, a mensagem vai para
`notification-order-created_error`, de onde pode ser reprocessada.

**Resiliência HTTP.** A chamada do Order ao Catalog tem retry com backoff exponencial, timeout de 3 s por
tentativa e 10 s no total, e circuit breaker (`AddStandardResilienceHandler`).

**Preço como snapshot.** O preço vem sempre do Catalog, nunca do cliente, e é gravado no item: mudanças
futuras de preço não alteram pedidos registrados.

**Rastreio de ponta a ponta.** O OpenTelemetry propaga o contexto W3C Trace Context nos headers HTTP e nas
mensagens do RabbitMQ (inclusive pelo outbox): um único trace cobre o pedido do gateway ao Notification. O
gateway também garante um `X-Correlation-Id`, que o Order grava no evento e que vira atributo dos spans e dos
logs. Com qualquer um dos dois identificadores, a requisição é encontrada nos logs de todos os serviços:

```text
info: OrderService.Application.OrderAppService[0] => ... => CorrelationId:bfd9e746-... Pedido 186676af-... registrado ...
info: NotificationService.Consumers.OrderCreatedConsumer[0] => CorrelationId:bfd9e746-... EventId:... OrderCreated v1 recebido (tentativa 1)
info: NotificationService.Email.SimulatedEmailSender[0] => CorrelationId:bfd9e746-... E-mail simulado enviado para a***@exemplo.com ...
```

O e-mail do cliente aparece mascarado: os logs são centralizados no Loki e não precisam do endereço completo.

**Gateway que preserva o Host.** Com `RequestHeaderOriginalHost`, o header `Location` aponta para o
endereço público do gateway, e não para o endereço interno do serviço.

**Health checks: liveness, readiness e visão geral.** Todo serviço expõe três endpoints:

| Endpoint | Pergunta | Consulta |
|---|---|---|
| `/health/live` | O processo responde? | Nada |
| `/health/ready` | Consegue cumprir sua função agora? Degraded conta como **não pronto** (503) | Só as dependências essenciais |
| `/health` | Visão geral | Todos os checks; os não essenciais falham como Degraded |

A readiness de cada serviço inclui apenas o que ele não pode dispensar:

| Serviço | Readiness depende de | Fica de fora |
|---|---|---|
| Catalog | PostgreSQL | — |
| Order | PostgreSQL | RabbitMQ: com o outbox, pedidos continuam sendo aceitos com o broker fora |
| Notification | RabbitMQ | — (consumir eventos é a única função dele) |
| Gateway | — | — |

O sinal de entrega do Order é o check `order-outbox`: eventos gravados há mais de 30 s e ainda não
entregues deixam o `/health` geral **Degraded**, sem tirar o Order da readiness. O check do próprio
MassTransit não serve para isso, porque avalia endpoints de recebimento e o Order não tem nenhum.

O Docker Compose usa `/health/ready`. Com o RabbitMQ parado, o resultado validado no ambiente foi:

| | Order | Notification |
|---|---|---|
| `/health/ready` | 200, pedidos continuam sendo aceitos | 503 |
| `/health` | Degraded depois de 30 s (evento represado) | Degraded |
| Container | `healthy` | `unhealthy` |
| Broker de volta | evento entregue, Healthy | reconecta, consome os eventos e volta a `healthy` |

## Testes

```bash
dotnet test
```

Os testes não dependem de Docker: PostgreSQL vira SQLite e RabbitMQ vira o transporte em memória do
MassTransit (`AddMassTransitTestHarness`).

| Projeto | Tipo | O que cobre |
|---|---|---|
| `CatalogService.Tests/Domain` | Unitário | Invariantes de `Product`: preço, estoque, disponibilidade |
| `CatalogService.Tests/Application` | Unitário | `ProductService` com repositório falso: cadastro, consulta, estoque, métrica de produtos cadastrados |
| `CatalogService.Tests/Integration` | Integração | API real com SQLite: rotas, validação, ProblemDetails, EF |
| `OrderService.Tests/Domain` | Unitário | Invariantes de `Order`: e-mail, itens, total, cancelamento |
| `OrderService.Tests/Application` | Unitário | Criação de pedido: produto inexistente, estoque insuficiente, Catalog fora do ar, publicação do evento; spans `order.create`/`catalog.validate-items` e métricas de pedido por motivo de recusa |
| `OrderService.Tests/Infrastructure` | Unitário | `CatalogHttpClient` (parse, 404, 5xx, falha de conexão), check de eventos represados no outbox, composição da readiness e descarte de spans órfãos do Npgsql |
| `OrderService.Tests/Integration` | Integração | API real com SQLite e MassTransit em memória: 201, 400, 422, 503, cancelamento, evento entregue pelo outbox |
| `NotificationService.Tests/Consumers` | Integração | Consumo de `OrderCreated` no pipeline do MassTransit: envio, idempotência, retry e `Fault`, com as métricas de envio, falha, duplicata e duração |
| `NotificationService.Tests/Email` | Unitário | Máscara do e-mail nos logs |
| `NotificationService.Tests/Notifications` | Unitário | Registro de eventos processados |
| `NotificationService.Tests/Messaging` | Unitário | Broker como dependência da readiness |
| `NotificationService.Tests/Integration` | Integração | Evento consumido aparece em `GET /api/notifications` |
| `ApiGateway.Tests` | Integração | Roteamento, Host preservado, 404, 502, CorrelationId, CORS |

Os testes de integração de cada serviço também cobrem `/health/live`, `/health/ready` e `/health`.

O que os testes não cobrem (migrations do PostgreSQL e entrega pelo RabbitMQ real) é validado subindo o
ambiente com Docker Compose.

## Estrutura

```text
MicroCommerceLite/
├── src/
│   ├── ApiGateway/                 # YARP
│   ├── Services/
│   │   ├── CatalogService/         # Domain · Application · Infrastructure · Api
│   │   ├── OrderService/
│   │   └── NotificationService/
│   └── BuildingBlocks/
│       ├── Contracts/              # contratos de eventos (OrderCreated)
│       └── Observability/          # configuração comum do OpenTelemetry (sem regra de negócio)
├── tests/
│   ├── CatalogService.Tests/
│   ├── OrderService.Tests/
│   ├── NotificationService.Tests/
│   └── ApiGateway.Tests/
├── observability/                  # Collector, Prometheus, Loki, Tempo, Grafana (configs e dashboards)
│   └── chaos/                      # proxies do Toxiproxy para os experimentos de lentidão
├── infrastructure/postgres/        # init-databases.sh: cria o banco do Order
├── docs/                           # decisões arquiteturais, observabilidade e resultados dos cenários
├── docker-compose.yml              # ambiente completo (cada projeto em src/ tem seu Dockerfile)
├── docker-compose.chaos.yml        # opcional: Toxiproxy para injetar latência
├── Directory.Build.props           # configurações comuns de build
├── Directory.Packages.props        # versões centralizadas dos pacotes
├── .env.example
└── MicroCommerceLite.sln
```

## Limitações conhecidas e próximos passos

Escolhas deliberadas para manter o escopo pequeno, detalhadas em
[`docs/decisoes-arquiteturais.md`](docs/decisoes-arquiteturais.md):

- **Sem reserva de estoque.** O Order consulta a disponibilidade, mas não baixa o estoque: dois pedidos
  simultâneos podem usar a mesma unidade. Resolver exige reserva com compensação (Saga).
- **Idempotência em memória** no Notification: vale por instância e se perde num restart. Com réplicas, o
  caminho é o inbox do MassTransit com banco próprio.
- Fora do escopo por definição: autenticação, Kubernetes, Redis, Saga, Event Sourcing, CQRS, frontend,
  pagamentos e monitoramento avançado.
