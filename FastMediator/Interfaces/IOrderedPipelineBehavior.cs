namespace FastMediator.Interfaces
{
    /// <summary>
    /// Da implementare nei behavior per controllarne la posizione nella pipeline
    /// </summary>
    public interface IOrderedPipelineBehavior
    {
        /// <summary>
        /// Ordine di esecuzione: i valori più bassi vengono eseguiti prima. A parità di valore
        /// vale l'ordine di registrazione; i behavior senza ordine vengono eseguiti per ultimi.
        /// </summary>
        int Order { get; }
    }
}
