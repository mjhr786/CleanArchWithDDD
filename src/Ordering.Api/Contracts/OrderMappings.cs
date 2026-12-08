using Ordering.Application.Orders.Dtos;

namespace Ordering.Api.Contracts;

/// <summary>Hand-written mapping Application DTO -> HTTP response. Boring on purpose: no mapper library, no reflection, easy to debug.</summary>
internal static class OrderMappings
{
    public static OrderResponse ToResponse(this OrderDto order) => new(
        order.Id,
        order.CustomerId,
        order.Status,
        order.Currency,
        order.Total,
        order.ShippingAddress is null ? null : order.ShippingAddress.ToResponse(),
        order.CancellationReason,
        order.Lines.Select(line => line.ToResponse()).ToList());

    public static OrderLineResponse ToResponse(this OrderLineDto line) => new(
        line.LineId, line.ProductId, line.Sku, line.ProductName, line.UnitPrice, line.Quantity, line.LineTotal);

    public static ShippingAddressResponse ToResponse(this ShippingAddressDto address) => new(
        address.Recipient, address.Line1, address.Line2, address.City, address.PostalCode, address.CountryCode);

    public static OrderSummaryResponse ToResponse(this OrderSummaryDto summary) => new(
        summary.Id, summary.Status, summary.Currency, summary.Total, summary.LineCount);

    public static PagedResponse<OrderSummaryResponse> ToResponse(this PagedResult<OrderSummaryDto> page) => new(
        page.Items.Select(item => item.ToResponse()).ToList(), page.Page, page.PageSize, page.TotalCount, page.TotalPages);
}
