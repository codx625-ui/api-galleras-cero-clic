using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using SilogisApi.Models;

namespace SilogisApi.Services
{
    public readonly record struct MensajeTransmisionTv(DatosTvEnVivoDto? Datos, bool EventoFinalizado);

    public sealed class AdministradorTransmisionesTv
    {
        private readonly ConcurrentDictionary<int, ConcurrentDictionary<Guid, Channel<MensajeTransmisionTv>>> _suscriptores = new();
        private readonly ConcurrentDictionary<int, DatosTvEnVivoDto> _ultimosSnapshots = new();

        public async IAsyncEnumerable<DatosTvEnVivoDto> SuscribirseAsync(
            int eventoId,
            [EnumeratorCancellation] CancellationToken cancelar,
            bool enviarSnapshotInicial = true)
        {
            await foreach (var mensaje in SuscribirseConCierreAsync(eventoId, cancelar, enviarSnapshotInicial))
            {
                if (mensaje.EventoFinalizado)
                {
                    yield break;
                }

                if (mensaje.Datos is not null)
                {
                    yield return mensaje.Datos;
                }
            }
        }

        public async IAsyncEnumerable<MensajeTransmisionTv> SuscribirseConCierreAsync(
            int eventoId,
            [EnumeratorCancellation] CancellationToken cancelar,
            bool enviarSnapshotInicial = true)
        {
            var suscriptoresEvento = _suscriptores.GetOrAdd(
                eventoId,
                _ => new ConcurrentDictionary<Guid, Channel<MensajeTransmisionTv>>());
            var identificador = Guid.NewGuid();
            var canal = Channel.CreateBounded<MensajeTransmisionTv>(new BoundedChannelOptions(2)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest
            });

            suscriptoresEvento[identificador] = canal;

            if (enviarSnapshotInicial && _ultimosSnapshots.TryGetValue(eventoId, out var snapshotActual))
            {
                canal.Writer.TryWrite(new MensajeTransmisionTv(snapshotActual, false));
            }

            try
            {
                await foreach (var mensaje in canal.Reader.ReadAllAsync(cancelar))
                {
                    yield return mensaje;
                    if (mensaje.EventoFinalizado)
                    {
                        yield break;
                    }
                }
            }
            finally
            {
                canal.Writer.TryComplete();
                suscriptoresEvento.TryRemove(identificador, out _);
                if (suscriptoresEvento.IsEmpty)
                {
                    _suscriptores.TryRemove(new KeyValuePair<int, ConcurrentDictionary<Guid, Channel<MensajeTransmisionTv>>>(eventoId, suscriptoresEvento));
                    _ultimosSnapshots.TryRemove(eventoId, out _);
                }
            }
        }

        public int[] ObtenerEventosActivos()
        {
            return _suscriptores
                .Where(elemento => !elemento.Value.IsEmpty)
                .Select(elemento => elemento.Key)
                .ToArray();
        }

        public DatosTvEnVivoDto? ObtenerSnapshotEnCache(int eventoId)
        {
            return _ultimosSnapshots.TryGetValue(eventoId, out var snapshot)
                ? snapshot
                : null;
        }

        public void ActualizarCache(int eventoId, DatosTvEnVivoDto datos)
        {
            _ultimosSnapshots[eventoId] = datos;
        }

        public void Publicar(int eventoId, DatosTvEnVivoDto datos)
        {
            _ultimosSnapshots[eventoId] = datos;

            if (!_suscriptores.TryGetValue(eventoId, out var suscriptoresEvento))
            {
                return;
            }

            var mensaje = new MensajeTransmisionTv(datos, false);
            foreach (var canal in suscriptoresEvento.Values)
            {
                canal.Writer.TryWrite(mensaje);
            }
        }

        /// <summary>
        /// Notifica a todos los televisores y celulares conectados que el evento finalizó,
        /// limpia el caché en memoria y cierra los canales de transmisión de forma definitiva.
        /// </summary>
        public void PublicarCierreDefinitivo(int eventoId)
        {
            _ultimosSnapshots.TryRemove(eventoId, out _);

            if (!_suscriptores.TryRemove(eventoId, out var suscriptoresEvento))
            {
                return;
            }

            var mensajeCierre = new MensajeTransmisionTv(null, true);
            foreach (var canal in suscriptoresEvento.Values)
            {
                canal.Writer.TryWrite(mensajeCierre);
                canal.Writer.TryComplete();
            }
        }

        public bool HayPeleaEnRuedoEnCache(int eventoId)
        {
            return _ultimosSnapshots.TryGetValue(eventoId, out var snapshot)
                && snapshot.PeleaActual?.Estado == EstadoPelea.EnRuedo;
        }
    }
}
