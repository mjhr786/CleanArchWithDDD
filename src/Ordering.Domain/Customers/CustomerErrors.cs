using Ordering.Domain.Results;

namespace Ordering.Domain.Customers;

public static class CustomerErrors
{
    public static readonly Error DisplayNameRequired = new("DisplayNameRequired", "A customer needs a display name (1 to 100 characters).");
}
