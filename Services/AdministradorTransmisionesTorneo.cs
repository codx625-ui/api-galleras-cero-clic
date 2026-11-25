using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public sealed class AdministradorTransmisionesTorneo
    {
        private readonly ConcurrentDictionary<int, ConcurrentDictionary<Guid, Channel<EventoActualizacionTorneoDto>>> _suscriptores = new();

        public async IAsyncEnumerable<EventoActualizacionTorneoDto> SuscribirseAsync(
            int eventoId,
            [EnumeratorCancellation] CancellationToken cancelar)
        {
            var suscriptoresEvento = _suscriptores.GetOrAdd(
                eventoId,
                _ => new ConcurrentDictionary<Guid, Channel<EventoActualizacionTorneoDto>>());
            var identificador = Guid.NewGuid();
            var canal = Channel.CreateBounded<EventoActualizacionTorneoDto>(new BoundedChannelOptions(16)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest
            });

            suscriptoresEvento[identificador] = canal;

            try
            {
                await foreach (var datos in canal.Reader.ReadAllAsync(cancelar))
                {
                    yield return datos;
                }
            }
            finally
            {
                canal.Writer.TryComplete();
                suscriptoresEvento.TryRemove(identificador, out _);
                if (suscriptoresEvento.IsEmpty)
                {
                    _suscriptores.TryRemove(new KeyValuePair<int, ConcurrentDictionary<Guid, Channel<EventoActualizacionTorneoDto>>>(eventoId, suscriptoresEvento));
                }
            }
        }

        public void Publicar(int eventoId, string tipoEvento, int? peleaId = null)
        {
            if (!_suscriptores.TryGetValue(eventoId, out var suscriptoresEvento) || suscriptoresEvento.IsEmpty)
            {
                return;
            }

            var mensaje = new EventoActualizacionTorneoDto
            {
                EventoId = eventoId,
                PeleaId = peleaId,
                TipoEvento = tipoEvento,
                FechaUtc = DateTimeOffset.UtcNow
            };

            foreach (var canal in suscriptoresEvento.Values)
            {
                canal.Writer.TryWrite(mensaje);
            }
        }
    }
}
