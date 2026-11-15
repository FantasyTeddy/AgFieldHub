using System.Text.RegularExpressions;
using AgFieldHub.Testing;
using ArchUnitNET.Domain;
using ArchUnitNET.Fluent.Syntax.Elements.Types;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using ReflectionAssembly = System.Reflection.Assembly;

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

    /// <summary>All projects in src/, found from the folder structure so that new projects are checked too.</summary>
    private static readonly string[] AllProjects = FindSourceProjects();

    /// <summary>Every project except the core and the host is an adapter and may depend only on the core.</summary>
    private static readonly string[] Adapters = [.. AllProjects.Except([Core, Host])];

    private static readonly Dictionary<string, ReflectionAssembly> Assemblies =
        AllProjects.ToDictionary(name => name, LoadProject);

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

    private static string[] FindSourceProjects()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AgFieldHub.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException("The repository root (the folder containing AgFieldHub.slnx) was not found.");
        }

        return
        [
            .. new DirectoryInfo(Path.Combine(directory.FullName, "src")).GetDirectories()
                .Where(project => File.Exists(Path.Combine(project.FullName, project.Name + ".csproj")))
                .Select(project => project.Name)
                .Order(StringComparer.Ordinal),
        ];
    }

    private static ReflectionAssembly LoadProject(string name)
    {
        try
        {
            return ReflectionAssembly.Load(name);
        }
        catch (FileNotFoundException exception)
        {
            throw new InvalidOperationException($"The assembly of src/{name} was not found next to the architecture tests.", exception);
        }
    }

    /// <summary>Matches a namespace and all namespaces below it.</summary>
    private static string NamespacePattern(string rootNamespace) =>
        $@"^{Regex.Escape(rootNamespace)}(\..+)?$";
}
