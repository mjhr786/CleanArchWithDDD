namespace Ordering.Domain.Customers;

/// <summary>
/// Port for loading and storing <see cref="Customer"/> aggregates. Declared in the Domain, implemented in Infrastructure
/// (docs/08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md).
/// </summary>
public interface ICustomerRepository
{
    Task<Customer?> GetByIdAsync(CustomerId id, CancellationToken cancellationToken);

    void Add(Customer customer);
}
