namespace Inventory.Application.Messaging;

/// <summary>"Nothing to return": the result type of commands that only succeed or fail (like void, but usable as a type argument).</summary>
public readonly record struct Unit
{
    public static readonly Unit Value;
}
