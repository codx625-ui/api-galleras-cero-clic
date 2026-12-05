namespace SilogisApi.Models
{
    public enum EstadoEvento
    {
        Configuracion = 0,
        InscripcionAbierta = 1,
        InscripcionCerrada = 2,
        EnProgreso = 3,
        Finalizado = 4
    }

    public enum EstadoSanitarioGallo
    {
        Aprobado = 1,
        Observado = 2,
        Rechazado = 3
    }

    public enum EstadoPelea
    {
        Programada = 0,
        EnRuedo = 1,
        Pausada = 2,
        Finalizada = 3,
        Descalificada = 4
    }

    public enum ResultadoPelea
    {
        Pendiente = 0,
        VictoriaRoja = 1,
        VictoriaAzul = 2,
        Tablas = 3,
        DescalificacionRoja = 4,
        DescalificacionAzul = 5,
        DobleDescalificacion = 6
    }

    public enum MotivoFinalizacionPelea
    {
        Pendiente = 0,
        LimiteTiempo = 1,
        Nocaut = 2,
        Abandono = 3,
        Descalificacion = 4,
        PactoFinalizado = 5
    }

    public enum RolUsuario
    {
        Administrador = 1,
        Taquilla = 2,
        MesaInscripcionBalanza = 3,
        JuezPelea = 5,
        OperadorEmparejamientosPactos = 7,
        Tesorero = 12,
        SecretarioActa = 13,
        OperadorApuestas = 14,
        Duenio = 15,
        PropietarioPlataforma = 16,
        UsuarioComun = 17
    }

    /// <summary>
    /// Centraliza la jerarquia de autoridad de los roles por empresa y sus etiquetas oficiales.
    /// </summary>
    public static class JerarquiaRoles
    {
        public static readonly RolUsuario[] RolesSubordinadosOrdenados =
        {
            RolUsuario.Administrador,
            RolUsuario.Tesorero,
            RolUsuario.JuezPelea,
            RolUsuario.OperadorEmparejamientosPactos,
            RolUsuario.MesaInscripcionBalanza,
            RolUsuario.OperadorApuestas,
            RolUsuario.Taquilla
        };

        public static int ObtenerNivelJerarquico(RolUsuario rol) => rol switch
        {
            RolUsuario.PropietarioPlataforma => -1,
            RolUsuario.Duenio => 0,
            RolUsuario.Administrador => 1,
            RolUsuario.Tesorero => 2,
            RolUsuario.JuezPelea => 3,
            RolUsuario.OperadorEmparejamientosPactos => 4,
            RolUsuario.MesaInscripcionBalanza => 5,
            RolUsuario.OperadorApuestas => 6,
            RolUsuario.Taquilla => 7,
            RolUsuario.UsuarioComun => 90,
            _ => 99
        };

        public static bool EsRolDirectivo(RolUsuario rol) =>
            rol == RolUsuario.Duenio || rol == RolUsuario.Administrador;

        public static bool EsRolPropietarioPlataforma(RolUsuario rol) =>
            rol == RolUsuario.PropietarioPlataforma;

        public static bool EsRolSubordinadoValido(RolUsuario rol) => rol switch
        {
            RolUsuario.Administrador => true,
            RolUsuario.Tesorero => true,
            RolUsuario.JuezPelea => true,
            RolUsuario.OperadorEmparejamientosPactos => true,
            RolUsuario.MesaInscripcionBalanza => true,
            RolUsuario.OperadorApuestas => true,
            RolUsuario.Taquilla => true,
            _ => false
        };

        public static string ObtenerEtiquetaRol(RolUsuario rol) => rol switch
        {
            RolUsuario.PropietarioPlataforma => "Propietario de Plataforma",
            RolUsuario.Duenio => "Dueño",
            RolUsuario.Administrador => "Administrador General",
            RolUsuario.Tesorero => "Tesorero",
            RolUsuario.JuezPelea => "Juez de Pelea",
            RolUsuario.OperadorEmparejamientosPactos => "Operador de Emparejamientos y Pactos",
            RolUsuario.MesaInscripcionBalanza => "Inscripción y Balanza",
            RolUsuario.OperadorApuestas => "Operador de Apuestas",
            RolUsuario.Taquilla => "Control de Taquilla y Entradas",
            RolUsuario.SecretarioActa => "Secretario de Acta",
            RolUsuario.UsuarioComun => "Usuario común",
            _ => rol.ToString()
        };
    }

    public enum TipoPelea
    {
        TorneoOficial = 1,      // Suman al derbi, compiten en el Leaderboard oficial
        PactadaLibre = 2        // Desafíos casados extra-torneo: cronometrados pero NO suman al derbi
    }

    public enum LadoApuesta
    {
        Rojo = 1,
        Azul = 2
    }

    public enum EstadoAporteApuesta
    {
        Pendiente = 0,          // Registrado, esperando contraparte (0% emparejado)
        EmparejadoParcial = 1,  // Parte del aporte tiene contraparte, parte sigue en espera
        EmparejadoTotal = 2,    // 100% del monto aportado tiene contraparte
        Reembolsado = 3,        // Remanente no emparejado devuelto al apostador
        Liquidado = 4,          // Pelea resuelta, premio o devolucion entregada
        Cancelado = 5           // Cancelado antes del inicio
    }

    public enum EstadoEmparejamientoApuesta
    {
        Vigente = 1,            // Emparejado activo esperando resultado oficial
        Liquidado = 2,          // Liquidado segun fallo oficial
        Anulado = 3             // Anulado por cancelacion
    }

    public enum ModalidadApuesta
    {
        BolsaFifo = 0,          // Aporte individual en bolsa abierta P2P (cola o calce dirigido)
        PactoDirecto = 1,       // Acuerdo directo 1 contra 1 entre dos apostadores
        PactoGrupal = 2         // Acuerdo grupal (1 contra varios o varios contra varios)
    }

    public enum EstadoPactoApuesta
    {
        PendienteCustodia = 0,  // Pactado entre dueños; pendiente de cobro en caja de apuestas
        Vigente = 1,            // Pacto activo en juego esperando resultado oficial
        Liquidado = 2,          // Pacto liquidado segun fallo oficial
        Anulado = 3             // Pacto anulado antes de iniciar la pelea por mutuo acuerdo o correccion
    }

    public enum EstadoVentanaApuestas
    {
        SinAbrir = 0,               // Aun no se abre la ventana de apuestas publicas para esta pelea
        Abierta = 1,                // Ventana activa sin limite de tiempo hasta que el juez inicie el cierre
        CerradaPorTiempo = 2,       // Vencio el temporizador de la cuenta regresiva de cierre
        CerradaManual = 3,          // Cerrada manualmente por Operador o Administrador
        CerradaPorInicioPelea = 4,  // Cerrada automaticamente al iniciar el reloj de combate
        CuentaRegresivaCierre = 5   // Cuenta regresiva activa (ej. 5 min) disparada por el juez antes de cerrar
    }

    public enum CategoriaApuesta
    {
        VentanaPublica = 1,     // Apuesta registrada durante la ventana cronometrada de una pelea
        PactoDuenios = 2        // Apuesta pactada entre duenios de galpones (habilitada en todo momento)
    }

    public enum EstadoElegibilidadGallo
    {
        Disponible = 1,             // Apto y sin peleas aun
        Programado = 2,             // En pelea programada (puede recibir pacto de apuesta antes de soltar)
        EnPelea = 3,                // En ruedo o pausado (bloqueado)
        YaParticipo = 4,            // Ya participo en combate finalizado sin reingreso autorizado (bloqueado)
        HabilitadoReingreso = 5,    // Re-habilitado sanitariamente para volver a participar
        NoApto = 6                  // Observado/rechazado sanitariamente o galpon suspendida
    }
}
