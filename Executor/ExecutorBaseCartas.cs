using System.Globalization;
using System.Text.RegularExpressions;

namespace SqlCartas.Executor;

public record Carta(int Id, string Nome, string Edicao, string Raridade, string Ilustrador, double Preco);

// Executor real (RealSubject). Corre as queries sobre a tabela de cartas, que está em memória.
// Só percebe um subconjunto de SQL: SELECT com WHERE, ORDER BY e LIMIT.
// Não controla acessos, isso fica para o proxy. Mais tarde pode ser trocado por um motor SQL a sério.
public class ExecutorBaseCartas : IExecutorQueries
{
    private static readonly IReadOnlyList<Carta> Cartas = new List<Carta>
    {
        new(1,  "Dragão de Cinza",     "Aurora Antiga", "mitica",   "Marta Selva", 48.50),
        new(2,  "Guardião do Farol",   "Aurora Antiga", "rara",     "Tiago Brum",   9.90),
        new(3,  "Corsário das Marés",  "Marés de Ferro", "rara",    "Inês Vale",    7.25),
        new(4,  "Lobo de Geada",       "Aurora Antiga", "comum",    "Marta Selva",  0.80),
        new(5,  "Oráculo Submerso",    "Marés de Ferro", "mitica",  "Rui Calado",  35.00),
        new(6,  "Ferreiro de Estrelas","Marés de Ferro", "incomum", "Inês Vale",    2.40),
        new(7,  "Sentinela de Pedra",  "Aurora Antiga", "incomum",  "Tiago Brum",   1.95),
        new(8,  "Fénix de Cobre",      "Reino de Brasa", "mitica",  "Rui Calado",  62.00),
        new(9,  "Arqueira do Vale",    "Reino de Brasa", "rara",    "Marta Selva", 12.30),
        new(10, "Gato de Cinzas",      "Reino de Brasa", "comum",   "Inês Vale",    0.50),
        new(11, "Mago do Nevoeiro",    "Reino de Brasa", "incomum", "Tiago Brum",   3.10),
        new(12, "Colosso de Ferrugem", "Marés de Ferro", "rara",    "Rui Calado",   8.75),
    };

    private static readonly string[] OrdemColunas = { "id", "nome", "edicao", "raridade", "ilustrador", "preco" };

    private static readonly Dictionary<string, Func<Carta, object?>> Getters =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["id"] = c => c.Id,
            ["nome"] = c => c.Nome,
            ["edicao"] = c => c.Edicao,
            ["raridade"] = c => c.Raridade,
            ["ilustrador"] = c => c.Ilustrador,
            ["preco"] = c => c.Preco,
        };

    private static readonly Regex Estrutura = new(
        @"^\s*SELECT\s+(?<cols>.+?)\s+FROM\s+cartas" +
        @"(?:\s+WHERE\s+(?<where>.+?))?" +
        @"(?:\s+ORDER\s+BY\s+(?<ord>\w+)(?:\s+(?<dir>ASC|DESC))?)?" +
        @"(?:\s+LIMIT\s+(?<lim>\d+))?\s*;?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex Condicao = new(
        @"^\s*(?<col>\w+)\s*(?<op><>|!=|<=|>=|=|<|>)\s*(?:'(?<s>[^']*)'|(?<n>-?\d+(?:\.\d+)?))\s*$",
        RegexOptions.Compiled);

    public Task<ResultadoQuery> ExecutarAsync(PedidoQuery pedido) =>
        Task.FromResult(Executar(pedido.Query));

    public ResultadoQuery Executar(string query)
    {
        var m = Estrutura.Match(query);
        if (!m.Success)
            return ResultadoQuery.Falha(
                "Query não suportada. Formato: SELECT colunas FROM cartas [WHERE ...] [ORDER BY coluna [ASC|DESC]] [LIMIT n]");

        // Colunas a devolver
        var colsTxt = m.Groups["cols"].Value.Trim();
        var colunas = colsTxt == "*"
            ? OrdemColunas.ToList()
            : colsTxt.Split(',').Select(c => c.Trim()).ToList();
        foreach (var c in colunas)
            if (!Getters.ContainsKey(c))
                return ResultadoQuery.Falha($"Coluna desconhecida: {c}");

        // Filtro
        IEnumerable<Carta> dados = Cartas;
        if (m.Groups["where"].Success)
        {
            var condicoes = Regex.Split(m.Groups["where"].Value, @"\s+AND\s+", RegexOptions.IgnoreCase);
            foreach (var texto in condicoes)
            {
                var cm = Condicao.Match(texto);
                if (!cm.Success)
                    return ResultadoQuery.Falha($"Condição não suportada: {texto.Trim()}");
                var col = cm.Groups["col"].Value;
                if (!Getters.TryGetValue(col, out var getter))
                    return ResultadoQuery.Falha($"Coluna desconhecida: {col}");
                var op = cm.Groups["op"].Value;
                string? s = cm.Groups["s"].Success ? cm.Groups["s"].Value : null;
                double? n = cm.Groups["n"].Success
                    ? double.Parse(cm.Groups["n"].Value, CultureInfo.InvariantCulture)
                    : null;
                dados = dados.Where(c => Comparar(getter(c), op, s, n)).ToList();
            }
        }

        // Ordenação
        if (m.Groups["ord"].Success)
        {
            var ord = m.Groups["ord"].Value;
            if (!Getters.TryGetValue(ord, out var key))
                return ResultadoQuery.Falha($"Coluna desconhecida: {ord}");
            var desc = m.Groups["dir"].Success &&
                       m.Groups["dir"].Value.Equals("DESC", StringComparison.OrdinalIgnoreCase);
            var ordenado = desc
                ? dados.OrderByDescending(c => (IComparable)key(c)!)
                : dados.OrderBy(c => (IComparable)key(c)!);
            dados = ordenado.ThenBy(c => c.Id).ToList();
        }

        // Limite
        if (m.Groups["lim"].Success)
            dados = dados.Take(int.Parse(m.Groups["lim"].Value));

        var linhas = dados
            .Select(c => (IReadOnlyList<object?>)colunas.Select(col => Getters[col](c)).ToList())
            .ToList();

        return new ResultadoQuery(true, null, colunas, linhas);
    }

    private static bool Comparar(object? valor, string op, string? s, double? n)
    {
        if (valor is string vs)
            return s is not null && Aplica(string.Compare(vs, s, StringComparison.OrdinalIgnoreCase), op);
        if (valor is null || n is null)
            return false;
        return Aplica(Convert.ToDouble(valor, CultureInfo.InvariantCulture).CompareTo(n.Value), op);
    }

    private static bool Aplica(int c, string op) => op switch
    {
        "=" => c == 0,
        "!=" or "<>" => c != 0,
        "<" => c < 0,
        ">" => c > 0,
        "<=" => c <= 0,
        ">=" => c >= 0,
        _ => false
    };
}
