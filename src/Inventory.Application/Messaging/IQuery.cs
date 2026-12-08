namespace Inventory.Application.Messaging;

/// <summary>A request to READ state. Must not change anything, so it gets no transaction and loads no aggregate.</summary>
public interface IQuery<TResult>;
