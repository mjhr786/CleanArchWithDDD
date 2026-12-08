using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Customers;

namespace Ordering.Infrastructure.Persistence.Repositories;

public sealed class CustomerRepository(OrderingDbContext dbContext) : ICustomerRepository
{
    public Task<Customer?> GetByIdAsync(CustomerId id, CancellationToken cancellationToken) =>
        dbContext.Customers.FirstOrDefaultAsync(customer => customer.Id == id, cancellationToken);

    public void Add(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        dbContext.Customers.Add(customer);
    }
}
