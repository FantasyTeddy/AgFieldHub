using System.Text.RegularExpressions;
using AgFieldHub.Testing;
using ArchUnitNET.Domain;
using ArchUnitNET.Fluent.Syntax.Elements.Types;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace AgFieldHub.ArchitectureTests;

/// <summary>
/// Checks the dependency rules of ADR-0014 and ADR-0021.
/// </summary>
/// <remarks>
/// Rules also pass for projects that contain no types yet (<c>WithoutRequiringPositiveResults</c>).
/// </remarks>
[Requirement("NFR-06")]
public class DependencyRulesTests
{
    private const string Core = "AgFieldHub.Core";
    private const string Host = "AgFieldHub.Host";
    private const string IsoXmlFormat = "AgFieldHub.Formats.IsoXml";
    private const string Storage = "AgFieldHub.Storage";

    private const string AspNetCoreNamespace = "Microsoft.AspNetCore";
    private const string EntityFrameworkCoreNamespace = "Microsoft.EntityFrameworkCore";
    private const string IsoXmlLibraryNamespace = "Dev4Agriculture";

    /// <summary>Projects that may depend only on the core.</summary>
    private static readonly string[] Adapters =
    [
        "AgFieldHub.Formats.AgShareJson",
        IsoXmlFormat,
        "AgFieldHub.Formats.GeoJson",
        "AgFieldHub.Formats.Kml",
        "AgFieldHub.Connectors.AgShare",
        "AgFieldHub.WebApi",
        Storage,
    ];

    private static readonly string[] AllProjects = [Core, .. Adapters, Host];

    private static readonly Dictionary<string, System.Reflection.Assembly> Assemblies =
        AllProjects.ToDictionary(name => name, name => System.Reflection.Assembly.Load(name));

    private static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies([.. Assemblies.Values])
        .Build();

    public static TheoryData<string> AdapterNames => new(Adapters);

    [Fact]
    public void Core_does_not_depend_on_other_projects()
    {
        TypesIn(Core)
            .Should().NotDependOnAny(TypesIn(AllProjects.Except([Core]).ToArray()))
            .WithoutRequiringPositiveResults()
            .Check(Architecture);
    }

    [Fact]
    public void Core_does_not_depend_on_AspNetCore()
    {
        TypesIn(Core)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(NamespacePattern(AspNetCoreNamespace))
            .WithoutRequiringPositiveResults()
            .Check(Architecture);
    }

    [Theory]
    [MemberData(nameof(AdapterNames))]
    public void Adapter_depends_only_on_core(string adapter)
    {
        TypesIn(adapter)
            .Should().NotDependOnAny(TypesIn(AllProjects.Except([adapter, Core]).ToArray()))
            .WithoutRequiringPositiveResults()
            .Check(Architecture);
    }

    [Fact]
    public void IsoXml_library_is_used_only_in_IsoXml_format()
    {
        TypesNotIn(IsoXmlFormat)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(NamespacePattern(IsoXmlLibraryNamespace))
            .WithoutRequiringPositiveResults()
            .Check(Architecture);
    }

    [Fact]
    public void EntityFrameworkCore_is_used_only_in_storage_and_host()
    {
        TypesNotIn(Storage, Host)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(NamespacePattern(EntityFrameworkCoreNamespace))
            .WithoutRequiringPositiveResults()
            .Check(Architecture);
    }

    private static GivenTypesConjunction TypesIn(params string[] projects) =>
        Types().That().ResideInAssembly(Assemblies[projects[0]], [.. projects.Skip(1).Select(name => Assemblies[name])]);

    private static GivenTypesConjunction TypesNotIn(params string[] projects) =>
        Types().That().DoNotResideInAssembly(Assemblies[projects[0]], [.. projects.Skip(1).Select(name => Assemblies[name])]);

    /// <summary>Matches a namespace and all namespaces below it.</summary>
    private static string NamespacePattern(string rootNamespace) =>
        $@"^{Regex.Escape(rootNamespace)}(\..+)?$";
}
