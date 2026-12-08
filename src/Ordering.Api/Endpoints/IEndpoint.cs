namespace Ordering.Api.Endpoints;

/// <summary>
/// The registration convention: ONE class per feature (CreateOrder, SubmitOrder, ...), each saying where it lives and how it
/// is documented. <see cref="EndpointRegistration"/> finds every implementation, so adding a feature means adding one file
/// and touching nothing else (docs/06-presentation/thin-endpoints-fat-domain.md).
/// </summary>
public interface IEndpoint
{
    /// <summary>Maps this feature's route onto the versioned "orders" group.</summary>
    void Map(RouteGroupBuilder orders);
}
