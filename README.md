# SQL Cartas

Activity Provider para a Inven!RA, feito para a UC de Arquitetura. A atividade são desafios de SQL
sobre uma base de dados de cartas colecionáveis. Está feito em ASP.NET (minimal API, C#) e
alojado em https://sqlcartas.onrender.com/sqlcartas/

## Pedidos da Inven!RA

- config_url: GET /sqlcartas/configuracao.html
- json_params_url: GET /sqlcartas/json-params
- user_url (deploy): GET ou POST /sqlcartas/deploy
- analytics_list_url: GET /sqlcartas/lista-analytics
- analytics_url: POST /sqlcartas/analytics

O serviço "Provide activity" ainda não está feito. Para o aluno já existem
GET /sqlcartas/desafios, POST /sqlcartas/{activityID}/executar e, para o analytics
"Histórico de queries", GET /sqlcartas/{activityID}/historico/{stdId}.

## Padrão Proxy

Como o aluno escreve SQL à vontade, as queries não vão diretamente para o executor. Passam por um
proxy que controla o que entra.

- Subject: `IExecutorQueries` (Executor/IExecutorQueries.cs)
- RealSubject: `ExecutorBaseCartas` (Executor/ExecutorBaseCartas.cs)
- Proxy: `ProxyExecutorQueries` (Executor/ProxyExecutorQueries.cs)
- Cliente: `ServicoDesafios` (Desafios/ServicoDesafios.cs), que só conhece a interface

O proxy aplica o limite de tentativas por desafio (`max_tentativas`), aceita só queries SELECT de
uma instrução, dá 2 segundos de tempo limite, devolve no máximo 100 linhas e regista cada tentativa
no `ArmazemAnalytics`, que é de onde saem os analytics.

## Limitações

- O executor real é um motor pequeno que só percebe SELECT com WHERE, ORDER BY e LIMIT, sobre uma
  tabela `cartas` com 12 cartas de exemplo. Como o resto do código só depende da interface, dá para
  o trocar por SQLite sem mexer no proxy.
- O tempo limite devolve o erro ao aluno, mas não interrompe a execução que ficou pendente.
- Os analytics ficam em memória, por isso perdem-se quando o serviço reinicia.
- "Dicas pedidas" está sempre a 0 e o parâmetro `permitir_dicas` ainda não é usado.

## Diagramas

Na pasta `diagramas`: diagrama_componentes.png e diagrama_sequencia.png. São os diagramas da proposta
inicial, atualizados com o padrão Proxy. Os componentes do padrão têm o nome da classe entre
parênteses: Motor de desafios (`ServicoDesafios`), Proxy de queries (`ProxyExecutorQueries`),
Executor de queries (`ExecutorBaseCartas`) e Instâncias e analytics (`ArmazemAnalytics`).
O serviço de acesso (Provide activity) e as dicas aparecem no desenho mas ainda não estão no código.

Para correr localmente: `dotnet run`.
