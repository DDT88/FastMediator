using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using FastMediator.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace FastMediator.Dispatch
{
    /// <summary>
    /// Stato della pipeline di un tipo di richiesta, determinato alla prima chiamata.
    /// Le registrazioni di un container non cambiano dopo la costruzione, quindi vale per sempre.
    /// </summary>
    internal enum PipelineState
    {
        Unknown = 0,
        /// <summary>Nessun behavior utile: l'handler viene invocato direttamente.</summary>
        Direct,
        /// <summary>Almeno un behavior da eseguire.</summary>
        Behaviors
    }

    internal static class PipelineResolver
    {
        /// <summary>
        /// Risolve tutti i servizi del tipo indicato evitando la copia quando il container
        /// restituisce già un array (è il caso di Microsoft.Extensions.DependencyInjection).
        /// </summary>
        public static T[] GetAll<T>(IServiceProvider provider) where T : class
        {
            var services = provider.GetServices<T>();
            return services as T[] ?? services.ToArray();
        }

        /// <summary>
        /// Ordina i behavior per Order crescente, mantenendo l'ordine di registrazione a parità di valore.
        /// L'array ricevuto non viene mai modificato: con behavior singleton il container può
        /// restituire la stessa istanza a chiamate concorrenti.
        /// </summary>
        public static TBehavior[] SortByOrder<TBehavior>(TBehavior[] behaviors) where TBehavior : class
        {
            var previous = OrderOf(behaviors[0]);
            for (int i = 1; i < behaviors.Length; i++)
            {
                var current = OrderOf(behaviors[i]);
                if (current < previous)
                    return SortCopy(behaviors);
                previous = current;
            }

            return behaviors;
        }

        private static TBehavior[] SortCopy<TBehavior>(TBehavior[] behaviors) where TBehavior : class
        {
            // Insertion sort: stabile e senza allocazioni oltre alla copia.
            var sorted = (TBehavior[])behaviors.Clone();
            for (int i = 1; i < sorted.Length; i++)
            {
                var item = sorted[i];
                var order = OrderOf(item);
                int j = i - 1;
                while (j >= 0 && OrderOf(sorted[j]) > order)
                {
                    sorted[j + 1] = sorted[j];
                    j--;
                }
                sorted[j + 1] = item;
            }

            return sorted;
        }

        private static int OrderOf(object behavior)
            => behavior is IOrderedPipelineBehavior ordered ? ordered.Order : int.MaxValue;

        public static InvalidOperationException HandlerNotFound(Type requestType)
            => new($"Nessun handler registrato per la richiesta '{requestType.FullName}'.");

        /// <summary>
        /// Converte un'eccezione lanciata in modo sincrono in un task fallito (o annullato,
        /// per <see cref="OperationCanceledException"/>), conservandone lo stack trace.
        /// </summary>
        public static async Task<T> Faulted<T>(Exception exception)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            ExceptionDispatchInfo.Throw(exception);
            return default!;
        }
    }
}
