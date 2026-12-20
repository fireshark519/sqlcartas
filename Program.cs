using System.Net;
using System.Text.Json;
using SqlCartas;
using SqlCartas.Analytics;
using SqlCartas.Desafios;
using SqlCartas.Executor;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

// Padrão Proxy: o ServicoDesafios recebe o proxy (IExecutorQueries) e não o executor real.
builder.Services.AddSingleton<ArmazemAnalytics>();
builder.Services.AddSingleton<ExecutorBaseCartas>();
builder.Services.AddSingleton<IExecutorQueries>(sp => new ProxyExecutorQueries(
    sp.GetRequiredService<ExecutorBaseCartas>(),
    sp.GetRequiredService<ArmazemAnalytics>(),
    TimeSpan.FromSeconds(2)));
builder.Services.AddSingleton(sp => new ServicoDesafios(
    sp.GetRequiredService<IExecutorQueries>(),
    sp.GetRequiredService<ExecutorBaseCartas>(),
    sp.GetRequiredService<ArmazemAnalytics>()));

var app = builder.Build();
app.UseCors();

string Base(HttpRequest r)
{
    var local = r.Host.Host == "localhost" || r.Host.Host == "127.0.0.1";
    return $"{(local ? r.Scheme : "https")}://{r.Host}";
}

// Lê o activityID da query string ou do corpo (JSON ou form)
async Task<string> GetActivityId(HttpRequest r)
{
    if (r.Query.TryGetValue("activityID", out var q) && q.Count > 0) return q.ToString();
    try
    {
        if (r.HasFormContentType)
        {
            var f = await r.ReadFormAsync();
            if (f.TryGetValue("activityID", out var v)) return v.ToString();
        }
        else if (r.ContentLength > 0)
        {
            using var doc = await JsonDocument.ParseAsync(r.Body);
            if (doc.RootElement.TryGetProperty("activityID", out var p)) return p.ToString();
        }
    }
    catch { }
    return "12345";
}

// 1. config_url
app.MapGet("/sqlcartas/configuracao.html", () => Results.Content(@"<!DOCTYPE html>
<html lang='pt'><head><meta charset='utf-8'><title>SQL Cartas: configuração</title></head>
<body>
<h2>SQL Cartas: configuração</h2>
<form>
  <label>Nível de dificuldade
    <select name='nivel_dificuldade'>
      <option value='basico'>Básico</option>
      <option value='intermedio'>Intermédio</option>
      <option value='avancado'>Avançado</option>
    </select>
  </label><br>
  <label><input type='checkbox' name='permitir_dicas' value='true' checked> Permitir dicas</label><br>
  <label>Máximo de tentativas (0 = ilimitado)
    <input type='number' name='max_tentativas' value='0' min='0'></label><br>
  <input type='hidden' name='desafios' value='1,2,3'>
  <p>Desafios de exemplo: 1, 2, 3</p>
</form>
</body></html>", "text/html; charset=utf-8"));

// 2. json_params_url
app.MapGet("/sqlcartas/json-params", () => Results.Json(new object[] {
    new { name = "desafios", type = "text/plain" },
    new { name = "nivel_dificuldade", type = "text/plain" },
    new { name = "permitir_dicas", type = "boolean" },
    new { name = "max_tentativas", type = "integer" }
}));

// 3. user_url (deploy): aceita GET e POST
app.MapMethods("/sqlcartas/deploy", new[] { "GET", "POST" }, async (HttpRequest r) =>
{
    var id = await GetActivityId(r);
    return Results.Json($"{Base(r)}/sqlcartas/{id}");
});

// 4. analytics_list_url
app.MapGet("/sqlcartas/lista-analytics", () => Results.Json(new
{
    qualAnalytics = new object[] {
        new { name = "Histórico de queries", type = "URL" }
    },
    quantAnalytics = new object[] {
        new { name = "Acedeu à atividade", type = "boolean" },
        new { name = "Desafios resolvidos", type = "integer" },
        new { name = "Queries executadas", type = "integer" },
        new { name = "Queries com erro", type = "integer" },
        new { name = "Dicas pedidas", type = "integer" },
        new { name = "Tempo na atividade (min)", type = "integer" }
    }
}));

// 5. analytics_url (POST): dados reais, registados pelo proxy; sem dados, devolve um exemplo
app.MapPost("/sqlcartas/analytics", async (HttpRequest r, ArmazemAnalytics armazem) =>
{
    var id = await GetActivityId(r);
    var alunos = armazem.Alunos(id);
    if (alunos.Count > 0)
    {
        var resposta = alunos.Select(a => new
        {
            inveniraStdID = a.StdId,
            quantAnalytics = new object[] {
                new { name = "Acedeu à atividade", type = "boolean", value = true },
                new { name = "Desafios resolvidos", type = "integer", value = a.DesafiosResolvidos },
                new { name = "Queries executadas", type = "integer", value = a.QueriesExecutadas },
                new { name = "Queries com erro", type = "integer", value = a.QueriesComErro },
                new { name = "Dicas pedidas", type = "integer", value = a.DicasPedidas },
                new { name = "Tempo na atividade (min)", type = "integer", value = a.TempoMinutos }
            },
            qualAnalytics = new object[] {
                new { name = "Histórico de queries", type = "URL",
                      value = $"{Base(r)}/sqlcartas/{id}/historico/{a.StdId}" }
            }
        }).ToList();
        return Results.Json(resposta);
    }

    return Results.Json(new object[] {
        new {
            inveniraStdID = "1001",
            quantAnalytics = new object[] {
                new { name = "Acedeu à atividade", type = "boolean", value = true },
                new { name = "Desafios resolvidos", type = "integer", value = 4 },
                new { name = "Queries executadas", type = "integer", value = 17 },
                new { name = "Queries com erro", type = "integer", value = 6 },
                new { name = "Dicas pedidas", type = "integer", value = 2 },
                new { name = "Tempo na atividade (min)", type = "integer", value = 38 }
            },
            qualAnalytics = new object[] {
                new { name = "Histórico de queries", type = "URL",
                      value = $"{Base(r)}/sqlcartas/{id}/historico/1001" }
            }
        }
    });
});

// Interface usada pelo aluno durante a atividade: lista de desafios e submissão de queries.
app.MapGet("/sqlcartas/desafios", () => Results.Json(
    ServicoDesafios.Catalogo.Select(d => new { id = d.Id, enunciado = d.Enunciado })));

app.MapPost("/sqlcartas/{activityID}/executar", async (string activityID, SubmissaoDto corpo, ServicoDesafios servico) =>
{
    if (string.IsNullOrWhiteSpace(corpo.InveniraStdID))
        return Results.BadRequest(new { erro = "inveniraStdID em falta." });

    var pedido = new PedidoQuery(activityID, corpo.InveniraStdID, corpo.Desafio,
                                 corpo.Query ?? "", corpo.MaxTentativas ?? 0);
    var (res, correto) = await servico.SubmeterAsync(pedido);
    return Results.Json(new
    {
        sucesso = res.Sucesso,
        correto,
        erro = res.Erro,
        colunas = res.Colunas,
        linhas = res.Linhas
    });
});

// URL do analytics qualitativo "Histórico de queries"
app.MapGet("/sqlcartas/{activityID}/historico/{stdId}", (string activityID, string stdId, ArmazemAnalytics armazem) =>
{
    var aluno = armazem.Aluno(activityID, stdId);
    if (aluno is null)
        return Results.NotFound("Sem dados para este aluno.");

    var linhas = string.Concat(aluno.Historico.Select(h =>
        $"<tr><td>{h.Hora:yyyy-MM-dd HH:mm:ss} UTC</td><td>{h.DesafioId}</td>" +
        $"<td><code>{WebUtility.HtmlEncode(h.Query)}</code></td>" +
        $"<td>{WebUtility.HtmlEncode(h.Resultado)}</td></tr>"));
    var html = "<!DOCTYPE html><html lang='pt'><head><meta charset='utf-8'><title>Histórico de queries</title></head>" +
               $"<body><h2>Histórico de queries ({WebUtility.HtmlEncode(stdId)})</h2>" +
               "<table border='1' cellpadding='4'><tr><th>Hora</th><th>Desafio</th><th>Query</th><th>Resultado</th></tr>" +
               linhas + "</table></body></html>";
    return Results.Content(html, "text/html; charset=utf-8");
});

app.MapGet("/", () => "SQL Cartas Activity Provider");
app.Run();