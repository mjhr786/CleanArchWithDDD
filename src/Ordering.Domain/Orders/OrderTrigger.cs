namespace Ordering.Domain.Orders;

/// <summary>The business actions that can move an order between statuses.</summary>
public enum OrderTrigger
{
    Submit = 1,
    Confirm = 2,
    Ship = 3,
    Cancel = 4,
}
