namespace Ordering.Application.Orders.Dtos;

/// <summary>One row of an order list: just enough to render a table, no lines.</summary>
public sealed record OrderSummaryDto(Guid Id, string Status, string? Currency, decimal Total, int LineCount);
