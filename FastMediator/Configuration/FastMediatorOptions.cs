using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FastMediator.Configuration
{
    /// <summary>
    /// Opzioni di configurazione per FastMediator
    /// </summary>
    public class FastMediatorOptions
    {
        /// <summary>
        /// Indica se i behavior diagnostici sono abilitati
        /// </summary>
        public bool EnableDiagnostics { get; set; } = false;

        /// <summary>
        /// Indica se il timing delle operazioni è abilitato
        /// </summary>
        public bool EnableTiming { get; set; } = false;

        /// <summary>
        /// Indica se il logging dettagliato è abilitato
        /// </summary>
        public bool EnableDetailedLogging { get; set; } = false;

        /// <summary>
        /// Indica se il behavior di validazione è abilitato (default true). Se disabilitato,
        /// le richieste senza altri behavior seguono il percorso veloce (nessuna pipeline).
        /// </summary>
        public bool EnableValidation { get; set; } = true;

        /// <summary>
        /// Factory per la creazione di logger
        /// </summary>
        public ILoggerFactory? LoggerFactory { get; set; }

        /// <summary>
        /// Modalità di registrazione degli handler
        /// </summary>
        public HandlerRegistrationMode RegistrationMode { get; set; } = HandlerRegistrationMode.Startup;

        /// <summary>
        /// Ciclo di vita degli handler trovati dalla scansione (default <see cref="ServiceLifetime.Transient"/>).
        /// Con <see cref="ServiceLifetime.Singleton"/> non viene allocato un handler per ogni chiamata,
        /// ma gli handler devono essere thread-safe e non dipendere da servizi scoped.
        /// </summary>
        public ServiceLifetime HandlerLifetime { get; set; } = ServiceLifetime.Transient;

        /// <summary>
        /// Lista dei tipi di request per cui fare il warmup all'avvio (solo per modalità ibrida)
        /// </summary>
        public List<Type> WarmupTypes { get; set; } = new List<Type>();
    }
}
