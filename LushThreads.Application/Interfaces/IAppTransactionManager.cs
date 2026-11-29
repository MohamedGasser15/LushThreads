namespace LushThreads.Application.Interfaces
{
    /// <summary>
    /// Coordinates atomic database transactions across repositories sharing the scoped DbContext.
    /// </summary>
    public interface IAppTransactionManager
    {
        Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> action,
            CancellationToken cancellationToken = default);

        Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default);
    }
}
