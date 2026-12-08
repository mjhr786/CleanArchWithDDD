using System.Xml.Linq;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests;

/// <summary>
/// Checks the .csproj files themselves. A forbidden reference then fails here even before
/// anyone writes a "using" statement for it.
/// </summary>
public class ProjectReferenceTests
{
    public static TheoryData<string, string[], string[]> Expected => new()
    {
        { "Ordering.Domain", [], [] },
        { "Ordering.Application", ["Ordering.Domain"], [] },
        { "Ordering.Infrastructure", ["Ordering.Application", "Ordering.Domain"], ["Microsoft.EntityFrameworkCore.Sqlite", "Microsoft.Extensions.Diagnostics.HealthChecks", "Microsoft.Extensions.Hosting.Abstractions"] },
        { "Ordering.Api", ["Ordering.Application", "Ordering.Domain", "Ordering.Infrastructure"], ["Asp.Versioning.Http", "Microsoft.AspNetCore.OpenApi"] },
    };

    [Theory]
    [MemberData(nameof(Expected))]
    public void Project_references_exactly_the_allowed_projects_and_packages(
        string project,
        string[] allowedProjects,
        string[] allowedPackages)
    {
        var document = XDocument.Load(RepositoryLayout.ProjectFile(project));

        var projectReferences = document.Descendants("ProjectReference")
            .Select(element => Path.GetFileNameWithoutExtension((string)element.Attribute("Include")!))
            .Order()
            .ToList();
        var packageReferences = document.Descendants("PackageReference")
            .Select(element => (string)element.Attribute("Include")!)
            .Order()
            .ToList();

        projectReferences.Should().Equal(allowedProjects.Order());
        packageReferences.Should().Equal(allowedPackages.Order());
    }
}
