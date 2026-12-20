namespace SqlCartas.Executor;

// Query submetida por um aluno, numa instância da atividade.
public record PedidoQuery(
    string ActivityId,
    string StdId,
    int DesafioId,
    string Query,
    int MaxTentativas = 0);

// Resultado da query, ou o erro que a impediu de correr.
public record ResultadoQuery(
    bool Sucesso,
    string? Erro,
    IReadOnlyList<string> Colunas,
    IReadOnlyList<IReadOnlyList<object?>> Linhas)
{
    public static ResultadoQuery Falha(string erro) =>
        new(false, erro, Array.Empty<string>(), Array.Empty<IReadOnlyList<object?>>());
}

// Interface comum ao executor real e ao proxy (o Subject do padrão Proxy).
public interface IExecutorQueries
{
    Task<ResultadoQuery> ExecutarAsync(PedidoQuery pedido);
}
