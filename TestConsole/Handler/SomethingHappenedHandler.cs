using FastMediator.Interfaces;
using Microsoft.Extensions.Logging;

public class SomethingHappenedHandler(ILogger<SomethingHappenedHandler> logger) : INotificationHandler<SomethingHappened>
{
    public void Handle(SomethingHappened notification)
    {
        logger.LogInformation("Evento gestito: {Message}", notification.Message);
    }
}