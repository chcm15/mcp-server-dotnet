# mcp-server-dotnet

Servidor MCP em C# que mostra, com um exemplo pequeno e testado, como desenhar ferramentas seguras e úteis para agentes de IA.

Projeto de estudo pessoal, com dados sintéticos.

## Problema

Um agente de IA usa ferramentas sem ver o código por trás delas. Ele depende do nome, da descrição, do esquema de entrada e do texto que volta. Quando a ferramenta lança exceção, devolve HTML cru, despeja centenas de itens ou altera dados na primeira chamada, o agente erra, gasta contexto ou faz algo que o usuário não pediu.

Este repositório resolve esses pontos em um domínio neutro: o acervo e as reservas de uma biblioteca comunitária fictícia, em memória, carregados de um JSON sintético.

## Arquitetura

Usa .NET 10 e o SDK oficial de C# do MCP (`ModelContextProtocol.AspNetCore` 2.4.1, versão estável).

```mermaid
flowchart LR
    cliente["Cliente MCP (assistente ou MCP Inspector)"]
    subgraph servidor["Servidor MCP em .NET"]
        transporte["Transporte: stdio (padrão) ou HTTP streamable"]
        filtro["ToolCallGuard: timeout e erros com isError"]
        ferramentas["Ferramentas do acervo e das reservas"]
        extras["Recurso biblioteca://regulamento e prompt plan_reservation"]
        tokens["ConfirmationTokenService"]
        store["LibraryStore em memória"]
    end
    seed["library-seed.json (dados sintéticos)"]

    cliente -->|"JSON-RPC"| transporte
    transporte --> filtro --> ferramentas
    transporte --> extras
    ferramentas --> tokens
    ferramentas --> store
    seed -->|"carregado na partida"| store
```

O servidor fica em `src/CommunityLibrary.McpServer`: `LibraryServerSetup` registra tudo em um só lugar e `Program.cs` só escolhe o transporte. Os testes xUnit, em `tests/`, conectam o cliente MCP do próprio SDK ao servidor.

## Como rodar

Pré-requisitos: .NET SDK 10. Para o MCP Inspector, Node 22. Não há chave, conta nem serviço externo.

```bash
dotnet build
dotnet test
```

Testar no MCP Inspector pelo stdio, depois do `dotnet build` (o Inspector inicia o servidor):

```bash
npx @modelcontextprotocol/inspector dotnet run --no-build --project src/CommunityLibrary.McpServer
```

Testar pelo HTTP streamable, que escuta só em `localhost`. No Inspector, escolha o transporte "Streamable HTTP" e a URL `http://localhost:5080/mcp`:

```bash
dotnet run --project src/CommunityLibrary.McpServer -- --http
npx @modelcontextprotocol/inspector
```

Exemplo genérico de configuração de cliente MCP (rode `dotnet build` antes; o formato `mcpServers` é o mais comum, mas confira onde o seu cliente guarda esse arquivo):

```json
{
  "mcpServers": {
    "biblioteca-comunitaria": {
      "command": "dotnet",
      "args": ["run", "--no-build", "--project", "/caminho/para/mcp-server-dotnet/src/CommunityLibrary.McpServer"]
    }
  }
}
```

Os limites ficam na seção `Library` de `appsettings.json` e podem ser trocados por variável de ambiente, por exemplo `Library__ToolTimeout=00:00:10`.

## Ferramentas expostas

| Ferramenta | O que faz | Anotações |
| --- | --- | --- |
| `search_books` | Busca por texto, tema e faixa etária, com paginação | somente leitura, idempotente |
| `get_book` | Detalhes de um livro e situação de cada exemplar | somente leitura, idempotente |
| `list_reader_reservations` | Reservas de um leitor, ativas ou todas | somente leitura, idempotente |
| `create_reservation` | Reserva um exemplar, em duas etapas, com chave de idempotência | altera dados, idempotente |
| `cancel_reservation` | Cancela uma reserva, em duas etapas | destrutiva, idempotente |

Todas têm `openWorldHint: false`, porque só tocam dados locais. Há também o recurso somente leitura `biblioteca://regulamento` (Markdown) e o prompt `plan_reservation`, que conduz a busca e a reserva com confirmação do usuário.

## Decisões

- **Erro vira resultado de ferramenta, não erro de protocolo.** O modelo lê `isError` e a mensagem e corrige a própria chamada; um erro JSON-RPC costuma chegar sem detalhe. Um filtro único (`ToolCallGuard`) faz a conversão, e todo erro traz `error` (código estável), `message` e `howToFix`. Falhas inesperadas viram mensagem genérica e o detalhe fica no log.
- **Token de confirmação, em vez de `confirm: true`.** Um booleano o modelo pode preencher já na primeira chamada, sem que o usuário veja nada. O token só existe depois de uma prévia, vale por 5 minutos, serve uma vez e fica preso aos mesmos argumentos. Assim o servidor garante o ciclo prévia, concordância do usuário e execução.
- **Idempotência verificada antes do token e de novo dentro da gravação.** Se a resposta se perder, repetir a chamada com a mesma `idempotencyKey` devolve a mesma reserva, mesmo com o token já gasto. A segunda verificação, dentro do mesmo lock da escrita, impede duplicar com chamadas simultâneas. A mesma chave com outros argumentos é recusada.
- **Timeout no filtro, não em cada ferramenta.** Toda ferramenta nova ganha o limite sem código extra, e o cancelamento chega até o store. A gravação acontece depois de qualquer espera, então um timeout nunca deixa reserva pela metade.
- **Poda no servidor.** Contexto custa caro e HTML não ajuda o modelo. A busca devolve no máximo 10 itens por página, corta sinopses em 160 caracteres (600 nos detalhes), remove HTML e scripts e diz o que foi cortado e como pedir a próxima página.
- **Esquemas que se explicam.** Cada argumento tem descrição, os ids trazem exemplo de formato e a faixa etária é um `enum`. Nomes de ferramentas em snake_case; argumentos em camelCase, como o SDK gera. Descrições em português, o idioma dos dados.
- **Regulamento gerado das constantes do código.** O texto que o modelo lê nunca diverge da regra aplicada.
- **stdout só para o protocolo.** No stdio, os logs vão para stderr; os dados ficam embutidos no assembly, então o servidor funciona a partir de qualquer pasta.
- **HTTP sem estado de sessão.** O servidor não faz pedidos ao cliente e todo o estado vive no store, então o modo `Stateless` do SDK basta.

## Testes

`dotnet test` roda 61 testes, sem rede:

- **Contrato:** lista exata de ferramentas, argumentos obrigatórios e opcionais, descrição em todo argumento, `enum` da faixa etária e anotações.
- **Erros:** livro inexistente, paginação inválida, argumento faltando, `enum` inválido, cada regra de negócio e sessão que segue funcionando depois de erros.
- **Poda:** tamanho da página, próxima página, corte de campos, HTML, scripts e entidades.
- **Confirmação:** prévia sem efeito, token inventado, vencido, reutilizado ou de outros argumentos.
- **Idempotência, timeout, recurso, prompt e transportes:** nova tentativa com a mesma chave, conflito de chave, chamada lenta interrompida, stdio com o servidor em processo filho e HTTP no servidor de testes em memória do ASP.NET Core.

O relógio é falso nos testes (`FakeTimeProvider`), para vencer tokens sem esperar. O `global.json` liga o Microsoft Testing Platform, que o xUnit v3 exige no `dotnet test` do .NET 10.

## Limitações e próximos passos

- Tudo fica em memória: reiniciar apaga reservas, tokens e chaves. Próximo passo: SQLite, com a chave de idempotência em índice único.
- Não há autenticação: o leitor é um argumento. No HTTP o servidor só aceita `localhost`. Próximo passo: autorização do MCP e leitor vindo da identidade.
- O token de confirmação não fica preso à sessão do cliente, e reservas não vencem sozinhas depois do prazo de retirada.
- O resultado é JSON em texto, sem `outputSchema`. O erro de argumento faltando traz a frase original do SDK, em inglês, dentro da mensagem em português.
- Não houve teste com um modelo real; os testes cobrem contrato e comportamento.

## Licença

MIT. Veja [LICENSE](LICENSE).
