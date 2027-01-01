using System.Reflection;
using System.Reflection.Emit;
using DeepSigma.Plugins.Abstractions;

namespace DeepSigma.Plugins.Test;

/// <summary>
/// Writes small plugin assemblies to disk, so tests can choose their name, version and classes without a project for each.
/// </summary>
internal static class GeneratedPlugin
{
    /// <summary>Saves an assembly whose plugins are named after their class and version, such as "Report 2.0".</summary>
    internal static void Save(string path, string assemblyName, Version version, IEnumerable<string> pluginClasses)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName(assemblyName) { Version = version }, typeof(object).Assembly);
        ModuleBuilder module = assembly.DefineDynamicModule(assemblyName);

        foreach (string pluginClass in pluginClasses)
        {
            TypeBuilder type = module.DefineType($"Generated.{pluginClass}", TypeAttributes.Public, typeof(object), [typeof(IPlugin)]);
            type.DefineDefaultConstructor(MethodAttributes.Public);

            Implement(type, "get_Id", typeof(Guid), [], il =>
            {
                il.DeclareLocal(typeof(Guid));
                il.Emit(OpCodes.Ldloc_0); // locals start zeroed, so this is Guid.Empty
            });
            Implement(type, "get_Name", typeof(string), [], il => il.Emit(OpCodes.Ldstr, $"{pluginClass} {version}"));
            Implement(type, "get_Description", typeof(string), [], il => il.Emit(OpCodes.Ldstr, ""));
            Implement(type, "get_Author", typeof(string), [], il => il.Emit(OpCodes.Ldstr, ""));
            Implement(type, nameof(IPlugin.ExecuteAsync), typeof(Task), [typeof(CancellationToken)],
                il => il.Emit(OpCodes.Call, typeof(Task).GetProperty(nameof(Task.CompletedTask))!.GetMethod!));

            type.CreateType();
        }

        assembly.Save(path);
    }

    private static void Implement(TypeBuilder type, string name, Type returnType, Type[] parameters, Action<ILGenerator> pushResult)
    {
        const MethodAttributes attributes = MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig;
        ILGenerator il = type.DefineMethod(name, attributes, returnType, parameters).GetILGenerator();
        pushResult(il);
        il.Emit(OpCodes.Ret);
    }
}
