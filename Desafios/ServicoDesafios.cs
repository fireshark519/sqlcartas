using System.Globalization;
using SqlCartas.Analytics;
using SqlCartas.Executor;

namespace SqlCartas.Desafios;

public record Desafio(int Id, string Enunciado, string QueryReferencia);

// Cliente do proxy. Corre a query do aluno pelo proxy e compara o resultado com o da query de
// referência, que corre diretamente no executor real porque é código nosso.
public class ServicoDesafios
{
    public static readonly IReadOnlyList<Desafio> Catalogo = new List<Desafio>
    {
        new(1, "Lista o nome das cartas míticas.",
            "SELECT nome FROM cartas WHERE raridade = 'mitica'"),
        new(2, "Que cartas da edição 'Aurora Antiga' custam mais de 5? Mostra o nome e o preço.",
            "SELECT nome, preco FROM cartas WHERE edicao = 'Aurora Antiga' AND preco > 5"),
        new(3, "Mostra as três cartas mais caras (nome e preço), da mais cara para a mais barata.",
            "SELECT nome, preco FROM cartas ORDER BY preco DESC LIMIT 3"),
    };

    private readonly IExecutorQueries _executorAluno;      // o proxy
    private readonly IExecutorQueries _executorReferencia; // o executor real
    private readonly ArmazemAnalytics _analytics;

    public ServicoDesafios(IExecutorQueries executorAluno, IExecutorQueries executorReferencia, ArmazemAnalytics analytics)
    {
        _executorAluno = executorAluno;
        _executorReferencia = executorReferencia;
        _analytics = analytics;
    }

    public async Task<(ResultadoQuery Resultado, bool Correto)> SubmeterAsync(PedidoQuery pedido)
    {
        var desafio = Catalogo.FirstOrDefault(d => d.Id == pedido.DesafioId);
        if (desafio is null)
            return (ResultadoQuery.Falha($"O desafio {pedido.DesafioId} não existe."), false);

        var resultado = await _executorAluno.ExecutarAsync(pedido);
        if (!resultado.Sucesso)
            return (resultado, false);

        var esperado = await _executorReferencia.ExecutarAsync(
            new PedidoQuery(pedido.ActivityId, pedido.StdId, desafio.Id, desafio.QueryReferencia));

        var ordenado = desafio.QueryReferencia.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase);
        var correto = Equivalentes(resultado, esperado, ordenado);
        if (correto)
            _analytics.RegistarResolvido(pedido.ActivityId, pedido.StdId, desafio.Id);

        return (resultado, correto);
    }

    private static bool Equivalentes(ResultadoQuery a, ResultadoQuery b, bool ordenado)
    {
        if (!a.Sucesso || !b.Sucesso || a.Colunas.Count != b.Colunas.Count || a.Linhas.Count != b.Linhas.Count)
            return false;

        var la = a.Linhas.Select(Texto).ToList();
        var lb = b.Linhas.Select(Texto).ToList();
        if (!ordenado)
        {
            la.Sort(StringComparer.Ordinal);
            lb.Sort(StringComparer.Ordinal);
        }
        return la.SequenceEqual(lb);
    }

    private static string Texto(IReadOnlyList<object?> linha) =>
        string.Join("|", linha.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)));
}
