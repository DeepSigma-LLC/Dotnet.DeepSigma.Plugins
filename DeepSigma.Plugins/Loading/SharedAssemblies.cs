using DeepSigma.Plugins.Abstractions;
using System.Reflection;
using System.Runtime.Loader;

namespace DeepSigma.Plugins.Loading;

/// <summary>
/// The assemblies that plugins must take from the host, even if they ship their own copy.
/// </summary>
/// <remarks>.NET treats the same interface loaded from two copies of a DLL as two different types, so the host would not
/// recognize a plugin that used its own copy of a contract.</remarks>
internal sealed class SharedAssemblies
{
    private static readonly string? FrameworkDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location);

    private readonly Dictionary<string, Assembly> _assemblies = new(StringComparer.OrdinalIgnoreCase);

    private SharedAssemblies(IEnumerable<Type> contracts)
    {
        // Most plugins only reference the abstractions, but one that uses IPluginManager references this assembly too.
        foreach (Assembly assembly in new[] { typeof(IPlugin).Assembly, typeof(IPluginManager).Assembly })
            _assemblies.Add(assembly.GetName().Name!, assembly);

        foreach (Type contract in contracts)
            AddWithReferences(contract.Assembly);
    }

    /// <summary>Shares only the plugin framework's own assemblies.</summary>
    internal static SharedAssemblies Default { get; } = new([]);

    /// <summary>Also shares the assemblies that define the contracts, and the assemblies those depend on.</summary>
    internal static SharedAssemblies For(IEnumerable<Type>? contracts) => contracts is null ? Default : new(contracts);

    internal Assembly? Find(AssemblyName name) => name.Name is null ? null : _assemblies.GetValueOrDefault(name.Name);

    /// <summary>A contract's methods can use types from other assemblies, so those must match the host's too.</summary>
    private void AddWithReferences(Assembly assembly)
    {
        if (!_assemblies.TryAdd(assembly.GetName().Name!, assembly) || IsFramework(assembly))
            return;

        AssemblyLoadContext loadContext = AssemblyLoadContext.GetLoadContext(assembly) ?? AssemblyLoadContext.Default;
        foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
        {
            try
            {
                AddWithReferences(loadContext.LoadFromAssemblyName(reference));
            }
            catch (FileNotFoundException)
            {
                // The host does not ship this dependency, so there is no host copy to share.
            }
        }
    }

    private static bool IsFramework(Assembly assembly) =>
        string.Equals(Path.GetDirectoryName(assembly.Location), FrameworkDirectory, StringComparison.OrdinalIgnoreCase);
}
