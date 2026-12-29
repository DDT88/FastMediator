using System;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace FastMediator.Behaviors
{
    /// <summary>
    /// Scrittura dei log dettagliati, condivisa tra il behavior sincrono e quello asincrono.
    /// </summary>
    internal static class RequestLog
    {
        // Condivise: ogni istanza di JsonSerializerOptions ricostruisce da zero i metadati dei tipi.
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            MaxDepth = 10,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public static void Request<TRequest>(ILogger logger, string requestId, string requestType, TRequest request)
        {
            if (!logger.IsEnabled(LogLevel.Information)) return;

            logger.LogInformation("[Request {RequestId}] {RequestType}: {Request}", requestId, requestType, Describe(request, logger));
        }

        public static void Response<TResponse>(ILogger logger, string requestId, string requestType, TimeSpan elapsed, TResponse response)
        {
            if (!logger.IsEnabled(LogLevel.Information)) return;

            if (IsUnitType(typeof(TResponse)))
            {
                logger.LogInformation("[Response {RequestId}] {RequestType} - Completata in {ElapsedMilliseconds:F2}ms",
                    requestId, requestType, elapsed.TotalMilliseconds);
                return;
            }

            logger.LogInformation("[Response {RequestId}] {RequestType} - Completata in {ElapsedMilliseconds:F2}ms: {Response}",
                requestId, requestType, elapsed.TotalMilliseconds, Describe(response, logger));
        }

        public static void Failure(ILogger logger, string requestId, string requestType, TimeSpan elapsed, Exception exception)
        {
            logger.LogError(exception, "[Exception {RequestId}] {RequestType} - Fallita dopo {ElapsedMilliseconds:F2}ms",
                requestId, requestType, elapsed.TotalMilliseconds);
        }

        private static string Describe<T>(T value, ILogger logger)
        {
            try
            {
                return JsonSerializer.Serialize(value, JsonOptions);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Impossibile serializzare {Type}", typeof(T).Name);
                return DescribeProperties(value);
            }
        }

        private static string DescribeProperties(object? value)
        {
            if (value is null) return "null";

            var builder = new StringBuilder().AppendLine("{");
            foreach (var property in value.GetType().GetProperties())
            {
                string? text;
                try { text = property.GetValue(value)?.ToString(); }
                catch { text = "[Errore durante l'accesso al valore]"; }

                builder.AppendLine($"  \"{property.Name}\": \"{text}\"");
            }

            return builder.Append('}').ToString();
        }

        private static bool IsUnitType(Type type) => type == typeof(ValueTuple) || type.Name == "Unit";
    }
}
