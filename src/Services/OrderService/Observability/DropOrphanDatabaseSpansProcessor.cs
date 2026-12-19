using System.Diagnostics;
using OpenTelemetry;

namespace OrderService.Observability;

/// <summary>
/// Descarta spans do Npgsql que iniciariam um trace próprio, ou seja, consultas sem operação pai.
/// </summary>
/// <remarks>
/// O serviço de entrega do outbox consulta o banco a cada segundo, fora de qualquer requisição:
/// sem este filtro, cada consulta viraria um trace no Tempo (dezenas de milhares por dia), escondendo
/// os traces que importam. Consultas feitas dentro de uma requisição ou de um consumo têm pai e são
/// mantidas. As métricas do banco não são afetadas.
/// </remarks>
internal sealed class DropOrphanDatabaseSpansProcessor : BaseProcessor<Activity>
{
    public const string NpgsqlSourceName = "Npgsql";

    public override void OnStart(Activity data)
    {
        if (data.Source.Name == NpgsqlSourceName && data.ParentSpanId == default)
        {
            // Sem a flag Recorded, o exportador ignora o span ao final.
            data.IsAllDataRequested = false;
            data.ActivityTraceFlags &= ~ActivityTraceFlags.Recorded;
        }
    }
}
