using DeepSigma.Plugins.Abstractions;

namespace DeepSigma.Plugins.Loading;

/// <summary>
/// Selects plugins by the contract they implement.
/// </summary>
internal static class PluginContracts
{
    internal static IReadOnlyList<T> Select<T>(IEnumerable<IPlugin> plugins) where T : class
    {
        List<T> matches = [];
        foreach (IPlugin plugin in plugins)
        {
            if (plugin is T match)
                matches.Add(match);
            else if (ImplementsAnotherCopyOf(typeof(T), plugin.GetType()))
                throw new InvalidOperationException(
                    $"Plugin '{plugin.GetType().FullName}' implements '{typeof(T).FullName}' from its own copy of " +
                    $"'{typeof(T).Assembly.GetName().Name}', so the host cannot use it. List typeof({typeof(T).Name}) as a " +
                    "shared contract when loading plugins.");
        }

        return matches;
    }

    private static bool ImplementsAnotherCopyOf(Type contract, Type pluginType)
    {
        if (contract.IsInterface)
            return pluginType.GetInterfaces().Any(i => i.FullName == contract.FullName);

        for (Type? type = pluginType.BaseType; type is not null; type = type.BaseType)
        {
            if (type.FullName == contract.FullName)
                return true;
        }

        return false;
    }
}
