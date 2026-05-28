# Sistema Distribuído de Notificações Assíncronas

Este repositório contém a implementação de um ecossistema distribuído para processamento assíncrono e resiliente de notificações. O projeto utiliza uma Arquitetura Orientada a Eventos (EDA) projetada para isolar o recebimento de requisições de alta volumetria do processamento efetivo de entrega (e-mail, push, SMS), garantindo escalabilidade, tolerância a falhas e segurança ponta a ponta.

## Arquitetura do Sistema

O fluxo de dados da solução baseia-se na segregação de responsabilidades entre ingestão (API Gateway) e processamento (Worker de Background):

```text
                       [ Cliente / Client ]
                                |
               (HTTPS POST com Token Bearer JWT)
                                v
               +---------------------------------+
               |           ApiGateway            |
               |       (ASP.NET Core 10)         |
               +---------------------------------+
                 |                             |
          (Persiste Estado)            (Publica Evento com)
                 |                     (Prioridade na Fila)
                 v                             v
       +-------------------+         +-------------------+
       |    PostgreSQL     |         |     RabbitMQ      |
       |   (Database v16)  |         |  (Message Broker) |
       +-------------------+         +-------------------+
                 ^                             |
          (Atualiza Estado)            (Consome Evento)
                 |                             v
               +---------------------------------+
               |       NotificationWorker        |
               |     (.NET Core Worker SDK)      |
               +---------------------------------+

````

# Componentes Principais

## ApiGateway (.NET 10 ASP.NET Core)
Ponto de entrada único do ecossistema. Responsável pela autenticação stateless de requisições via tokens JWT, validação estrutural dos payloads de notificação, persistência inicial do estado no banco de dados com status `pending` e publicação imediata da mensagem no Message Broker. Retorna o status HTTP `202 Accepted` instantaneamente para o cliente, liberando o thread HTTP.

## NotificationWorker (.NET 10 Worker Service)
Microsserviço desacoplado que opera como consumidor assíncrono das filas do RabbitMQ. Ele processa as mensagens de acordo com regras de prioridade estabelecidas, realiza a integração simulada ou real com os gateways de envio e atualiza o estado final da operação no banco de dados (`sent` ou `failed`).

## RabbitMQ (Message Broker)
Infraestrutura de mensageria configurada com exchanges diretas e suporte a níveis de prioridade, garantindo que notificações críticas (ex: tokens de segurança) sejam processadas à frente de notificações informativas.

## PostgreSQL (Camada de Persistência)
Banco de dados relacional isolado dentro da rede de containers que mantém o histórico, rastreabilidade e integridade transacional de cada notificação despachada pelo sistema.

---

# Mecanismos de Resiliência e Segurança

## Circuit Breaker e Políticas de Retry
O Worker e a API implementam loops adaptativos com retardo exponencial para mitigar quedas temporárias de conectividade entre os serviços, banco de dados e broker.

## Resiliência na Inicialização (Self-Healing Migration)
A API Gateway executa automaticamente um mecanismo programático de migração de banco de dados (`EF Core Migrate()`) com uma rotina interna de tentativas espaçadas. Isso garante que a aplicação espere o banco de dados estar totalmente operacional antes de abrir a porta HTTP.

## Segurança Baseada em JWT
Todos os endpoints de mutação da API são protegidos nativamente. O gateway atua como emissor (através de um endpoint dedicado de testes `/api/auth/token`) e validador da assinatura criptográfica `HMAC-SHA256` dos tokens recebidos no cabeçalho `Authorization`.

---

# Tecnologias Utilizadas

- .NET 10 Core (C#)
- ASP.NET Core Web API
- .NET Worker Services SDK
- Entity Framework Core 10 (Provedor Npgsql)
- PostgreSQL 16
- RabbitMQ 3.13 (com plugin de gerenciamento ativo)
- JWT (JSON Web Tokens)
- Swashbuckle / OpenAPI
- Docker
- Docker Compose

---

# Estrutura do Repositório

```plaintext
.
├── ApiGateway/                  # Código-fonte da API de Ingestão e Autenticação
│   ├── Controllers/             # Endpoints expostos (Notifications, Auth)
│   ├── Data/                    # Contexto do EF Core e Configuração de Entidades
│   ├── Models/                  # Modelos de Domínio e DTOs
│   ├── Services/                # Implementação do barramento de mensagens
│   ├── Dockerfile               # Instruções de build conteinerizado da API
│   └── Program.cs               # Configurações de Middlewares, DI e JWT
├── NotificationWorker/          # Código-fonte do Consumidor de Background
│   ├── Dockerfile               # Instruções de build conteinerizado do Worker
│   └── Worker.cs                # Lógica principal de consumo e processamento
└── docker-compose.yml           # Arquivo de orquestração de toda a infraestrutura
````

---

# Como Executar o Projeto via Docker

## Pré-requisitos

* Docker Engine instalado e operacional
* Docker Compose (v2.0+) configurado no ambiente operacional

## Passo a Passo

### 1. Navegue até a pasta raiz do projeto

```bash
cd ~/Downloads/SistemaNotificacao
```

### 2. Verifique portas ocupadas

Certifique-se de que não existam serviços locais utilizando as portas nativas:

* `5432`
* `5672`
* `15672`
* `5206`

Caso necessário, encerre-os antes de iniciar a infraestrutura.

### 3. Suba o ecossistema completo

```bash
docker compose up --build
```

### 4. Acesse os serviços

#### Swagger da API Gateway

```plaintext
http://localhost:5206/swagger
```

#### Painel Administrativo do RabbitMQ

```plaintext
http://localhost:15672
```

**Credenciais padrão:**

* Usuário: `admin`
* Senha: `adminpassword`

---

# Guia de Teste da API (Fluxo de Autenticação e Envio)

Para validar a integridade dos componentes, execute o roteiro abaixo diretamente pela interface Swagger.

---

## 1. Geração da Credencial JWT

Execute uma requisição `GET` no endpoint:

```http
GET /api/auth/token
```

Resposta esperada:

```json
{
  "token": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCIs..."
}
```

Copie o valor do token gerado (sem as aspas).

---

## 2. Ativação da Autorização no Swagger

1. Clique no botão **Authorize** (ícone de cadeado).
2. No campo **Value**, insira:

```plaintext
Bearer SEU_TOKEN_AQUI
```

Exemplo:

```plaintext
Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCIs...
```

3. Clique em **Authorize** e feche o modal.

---

## 3. Envio da Notificação Assíncrona

Execute uma requisição `POST` no endpoint:

```http
POST /api/Notifications
```

### Payload de Exemplo

```json
{
  "channel": "email",
  "recipient": "candidato.aprovado@empresa.com",
  "message": "Parabéns! Você foi aprovado no processo seletivo.",
  "priority": "high"
}
```

---

# Resultados Esperados

## Status HTTP 202 Accepted

O gateway deverá:

* Validar a assinatura do token JWT
* Registrar a mensagem provisoriamente na base PostgreSQL
* Realizar o roteamento prioritário na fila do RabbitMQ

## Processamento no Worker

No terminal onde o Docker Compose está em execução, será possível observar o microsserviço Worker:

* Capturando o evento de forma imediata
* Simulando o envio da notificação
* Atualizando o registro para o status definitivo na camada de dados


