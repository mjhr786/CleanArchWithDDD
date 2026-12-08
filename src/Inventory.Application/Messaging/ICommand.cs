namespace Inventory.Application.Messaging;

/// <summary>
/// A request to CHANGE state ("ReserveStockForOrder"). Named in the imperative; handled by exactly one handler.
/// <typeparamref name="TResult"/> is what the caller gets back on success (usually an id or <see cref="Unit"/>).
/// Commands are plain data: primitives only, so nothing from the Domain leaks to the Api.
/// </summary>
public interface ICommand<TResult>;
