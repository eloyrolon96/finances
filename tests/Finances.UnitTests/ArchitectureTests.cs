using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Finances.Domain;

namespace Finances.UnitTests;

public class ArchitectureTests
{
    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Assembly DomainAssembly = typeof(Money).Assembly;

    [Fact]
    public void The_domain_does_not_expose_floating_point()
    {
        var members =
            from type in DomainAssembly.GetExportedTypes()
            from member in type.GetMembers(Declared)
            where ExposedTypes(member).Any(UsesFloatingPoint)
            select $"{type.Name}.{member.Name}";

        var inherited =
            from type in DomainAssembly.GetExportedTypes()
            from parent in type.GetInterfaces().Append(type.BaseType ?? typeof(object))
            where UsesFloatingPoint(parent)
            select $"{type.Name} : {parent}";

        Assert.Empty(members.Concat(inherited));
    }

    [Fact]
    public void The_domain_only_uses_the_dotnet_base_library()
    {
        var external = DomainAssembly.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !name.StartsWith("System.", StringComparison.Ordinal));

        Assert.Empty(external);
    }

    // The compiler drops unused references, so the project file is checked too.
    [Fact]
    public void The_domain_project_declares_no_references()
    {
        var project = XDocument.Load(DomainProjectPath());

        var references = project.Descendants()
            .Where(element => element.Name.LocalName.EndsWith("Reference", StringComparison.Ordinal))
            .Select(element => element.ToString());

        Assert.Empty(references);
    }

    private static IEnumerable<Type> ExposedTypes(MemberInfo member) => member switch
    {
        FieldInfo { IsPublic: true } or FieldInfo { IsFamily: true } or FieldInfo { IsFamilyOrAssembly: true }
            => [((FieldInfo)member).FieldType],
        MethodBase { IsPublic: true } or MethodBase { IsFamily: true } or MethodBase { IsFamilyOrAssembly: true }
            => ((MethodBase)member).GetParameters()
                .Select(parameter => parameter.ParameterType)
                .Append((member as MethodInfo)?.ReturnType ?? typeof(void)),
        _ => [],
    };

    private static bool UsesFloatingPoint(Type type) =>
        type == typeof(float)
        || type == typeof(double)
        || (type.HasElementType && UsesFloatingPoint(type.GetElementType()!))
        || type.GetGenericArguments().Any(UsesFloatingPoint);

    private static string DomainProjectPath([CallerFilePath] string thisFile = "") =>
        Path.Combine(Path.GetDirectoryName(thisFile)!, "../../src/Finances.Domain/Finances.Domain.csproj");
}
