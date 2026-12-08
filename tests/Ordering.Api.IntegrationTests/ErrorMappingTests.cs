using System.Reflection;
using Ordering.Api.Http;
using Ordering.Application.Errors;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;
using Ordering.Domain.Shared;

namespace Ordering.Api.IntegrationTests;

/// <summary>
/// Keeps three things in step: the errors the application CAN produce, the table that maps them to HTTP, and the document
/// that explains the table. Adding an error and forgetting one of the other two fails here.
/// </summary>
public class ErrorMappingTests
{
    private const string DocumentPath = "docs/06-presentation/error-handling-and-problem-details.md";

    private static IEnumerable<Error> AllKnownErrors()
    {
        var catalogues = new[] { typeof(OrderErrors), typeof(ApplicationErrors), typeof(SharedErrors), typeof(CustomerErrors) };
        foreach (var field in catalogues.SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static)).Where(field => field.FieldType == typeof(Error)))
        {
            yield return (Error)field.GetValue(null)!;
        }

        // Errors built by a method because their text depends on arguments.
        yield return OrderErrors.InvalidStateTransition(OrderStatus.Draft, OrderTrigger.Ship);
        yield return OrderErrors.InvalidShippingAddress("x");
        yield return ApplicationErrors.ValidationFailed([new Ordering.Application.Validation.ValidationFailure("A", "b")]);
    }

    [Fact]
    public void Every_error_the_application_can_produce_has_an_HTTP_mapping()
    {
        var unmapped = AllKnownErrors().Select(error => error.Code).Where(code => !ErrorHttpMapping.TryGet(code, out _)).ToList();

        unmapped.Should().BeEmpty($"add each new error to ErrorHttpMapping and to {DocumentPath}");
    }

    [Fact]
    public void Every_mapped_code_is_documented_in_the_status_table_with_the_same_status()
    {
        var lines = File.ReadAllLines(Path.Combine(RepositoryRoot(), DocumentPath));

        foreach (var code in ErrorHttpMapping.MappedCodes)
        {
            ErrorHttpMapping.TryGet(code, out var rule);
            var row = lines.FirstOrDefault(line => line.StartsWith("| `" + code + "`", StringComparison.Ordinal));
            row.Should().NotBeNull($"the table in {DocumentPath} needs a row for {code}");
            row.Should().Contain($"| {rule.Status} |", $"the documented status of {code} must match ErrorHttpMapping");
        }
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && directory.GetFiles("*.sln").Length == 0)
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Could not find the repository root.");
    }
}
