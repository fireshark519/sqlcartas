namespace SqlCartas.Analytics;

public record EntradaHistorico(DateTime Hora, int DesafioId, string Query, string Resultado);

public record ResumoAluno(
    string StdId,
    int DesafiosResolvidos,
    int QueriesExecutadas,
    int QueriesComErro,
    int DicasPedidas,
    int TempoMinutos,
    IReadOnlyList<EntradaHistorico> Historico);

// Analytics guardados em memória, por (activityID, Inven!RAstdID).
public class ArmazemAnalytics
{
    private class Dados
    {
        public DateTime Primeiro;
        public DateTime Ultimo;
        public int Executadas;
        public int ComErro;
        public int Dicas = 0;
        public HashSet<int> Resolvidos = new();
        public List<EntradaHistorico> Historico = new();
        public Dictionary<int, int> Tentativas = new();
    }

    private readonly object _lock = new();
    private readonly Dictionary<(string Act, string Std), Dados> _dados = new();

    private Dados Obter(string act, string std)
    {
        if (!_dados.TryGetValue((act, std), out var d))
        {
            var agora = DateTime.UtcNow;
            d = new Dados { Primeiro = agora, Ultimo = agora };
            _dados[(act, std)] = d;
        }
        return d;
    }

    public void RegistarAcesso(string act, string std)
    {
        lock (_lock) { Obter(act, std).Ultimo = DateTime.UtcNow; }
    }

    public int Tentativas(string act, string std, int desafio)
    {
        lock (_lock) { return Obter(act, std).Tentativas.GetValueOrDefault(desafio); }
    }

    public void RegistarQuery(string act, string std, int desafio, string query, bool sucesso, string detalhe)
    {
        lock (_lock)
        {
            var d = Obter(act, std);
            d.Executadas++;
            if (!sucesso) d.ComErro++;
            d.Tentativas[desafio] = d.Tentativas.GetValueOrDefault(desafio) + 1;
            d.Ultimo = DateTime.UtcNow;
            d.Historico.Add(new EntradaHistorico(d.Ultimo, desafio, query, detalhe));
        }
    }

    public void RegistarResolvido(string act, string std, int desafio)
    {
        lock (_lock) { Obter(act, std).Resolvidos.Add(desafio); }
    }

    public ResumoAluno? Aluno(string act, string std)
    {
        lock (_lock)
        {
            return _dados.TryGetValue((act, std), out var d) ? Resumir(std, d) : null;
        }
    }

    public IReadOnlyList<ResumoAluno> Alunos(string act)
    {
        lock (_lock)
        {
            return _dados.Where(kv => kv.Key.Act == act)
                         .Select(kv => Resumir(kv.Key.Std, kv.Value))
                         .ToList();
        }
    }

    private static ResumoAluno Resumir(string std, Dados d) => new(
        std,
        d.Resolvidos.Count,
        d.Executadas,
        d.ComErro,
        d.Dicas,
        Math.Max(1, (int)Math.Ceiling((d.Ultimo - d.Primeiro).TotalMinutes)),
        d.Historico.ToList());
}
