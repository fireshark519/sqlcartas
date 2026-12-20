using System.Text.Json.Serialization;

namespace SqlCartas;

// Corpo do POST /sqlcartas/{activityID}/executar.
public record SubmissaoDto(
    string? InveniraStdID,
    int Desafio,
    string? Query,
    [property: JsonPropertyName("max_tentativas")] int? MaxTentativas);
