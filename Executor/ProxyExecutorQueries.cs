using System.Text.RegularExpressions;
using SqlCartas.Analytics;

namespace SqlCartas.Executor;

// Proxy de proteção e de registo. Antes de passar a query ao executor real, verifica o limite
// de tentativas, valida a query, limita o tempo e o número de linhas, e regista tudo nos analytics.
public class ProxyExecutorQueries : IExecutorQueries
{
    private const int MaxCaracteres = 1000;
    private const int MaxLinhas = 100;

    private static readonly Regex Proibidas = new(
        @"\b(INSERT|UPDATE|DELETE|DROP|ALTER|CREATE|TRUNCATE|PRAGMA|ATTACH|EXEC|EXECUTE|GRANT|REVOKE|MERGE|REPLACE)\b" +
        @"|--|/\*|;\s*\S",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly IExecutorQueries _real;
    private readonly ArmazemAnalytics _analytics;
    private readonly TimeSpan _tempoLimite;

    public ProxyExecutorQueries(IExecutorQueries real, ArmazemAnalytics analytics, TimeSpan tempoLimite)
    {
        _real = real;
        _analytics = analytics;
        _tempoLimite = tempoLimite;
    }

    public async Task<ResultadoQuery> ExecutarAsync(PedidoQuery pedido)
    {
        _analytics.RegistarAcesso(pedido.ActivityId, pedido.StdId);

        // 1. Limite de tentativas (não conta como tentativa, porque nada foi executado)
        if (pedido.MaxTentativas > 0 &&
            _analytics.Tentativas(pedido.ActivityId, pedido.StdId, pedido.DesafioId) >= pedido.MaxTentativas)
        {
            return ResultadoQuery.Falha("Limite de tentativas atingido para este desafio.");
        }

        // 2. Validação
        var erroValidacao = Validar(pedido.Query);
        if (erroValidacao is not null)
            return Registar(pedido, ResultadoQuery.Falha(erroValidacao));

        // 3. Execução com tempo limite
        ResultadoQuery resultado;
        var tarefa = Task.Run(() => _real.ExecutarAsync(pedido));
        var concluida = await Task.WhenAny(tarefa, Task.Delay(_tempoLimite));
        if (concluida == tarefa)
        {
            try { resultado = await tarefa; }
            catch (Exception ex) { resultado = ResultadoQuery.Falha($"Erro ao executar a query: {ex.Message}"); }
        }
        else
        {
            resultado = ResultadoQuery.Falha($"Tempo limite excedido ({_tempoLimite.TotalSeconds:0.##} s).");
        }

        // 4. Limite de linhas
        if (resultado.Sucesso && resultado.Linhas.Count > MaxLinhas)
            resultado = resultado with { Linhas = resultado.Linhas.Take(MaxLinhas).ToList() };

        // 5. Registo
        return Registar(pedido, resultado);
    }

    private static string? Validar(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return "A query está vazia.";
        if (query.Length > MaxCaracteres)
            return $"A query excede o tamanho máximo ({MaxCaracteres} caracteres).";
        if (!Regex.IsMatch(query, @"^\s*SELECT\b", RegexOptions.IgnoreCase))
            return "Só são permitidas queries SELECT (a base de dados é só de leitura).";
        if (Proibidas.IsMatch(query))
            return "A query contém instruções, comentários ou várias instruções que não são permitidas.";
        return null;
    }

    private ResultadoQuery Registar(PedidoQuery pedido, ResultadoQuery resultado)
    {
        var detalhe = resultado.Sucesso ? $"ok ({resultado.Linhas.Count} linhas)" : $"erro: {resultado.Erro}";
        _analytics.RegistarQuery(pedido.ActivityId, pedido.StdId, pedido.DesafioId,
                                 pedido.Query, resultado.Sucesso, detalhe);
        return resultado;
    }
}
