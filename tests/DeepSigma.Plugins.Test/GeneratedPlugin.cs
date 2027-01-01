using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Text;
using DeepSigma.Plugins.Abstractions;

namespace DeepSigma.Plugins.Test;

/// <summary>
/// Writes small plugin assemblies to disk, so tests can choose their name, version and classes without a project for each.
/// </summary>
internal static class GeneratedPlugin
{
    /// <summary>Saves an assembly whose plugins are named after their class and version, such as "Report 2.0".</summary>
    /// <param name="id">The ID of the plugins, or null for one that depends on the class.</param>
    /// <param name="name">The name of the plugins, or null for the usual one.</param>
    internal static void Save(string path, string assemblyName, Version version, IEnumerable<string> pluginClasses, Guid? id = null, string? name = null)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName(assemblyName) { Version = version }, typeof(object).Assembly);
        ModuleBuilder module = assembly.DefineDynamicModule(assemblyName);

        foreach (string pluginClass in pluginClasses)
        {
            TypeBuilder type = module.DefineType($"Generated.{pluginClass}", TypeAttributes.Public, typeof(object), [typeof(IPlugin)]);
            type.DefineDefaultConstructor(MethodAttributes.Public);

            Implement(type, "get_Id", typeof(Guid), il =>
            {
                Guid pluginId = id ?? new Guid(MD5.HashData(Encoding.UTF8.GetBytes(pluginClass)));
                il.Emit(OpCodes.Ldstr, pluginId.ToString());
                il.Emit(OpCodes.Newobj, typeof(Guid).GetConstructor([typeof(string)])!);
            });
            Implement(type, "get_Name", typeof(string), il => il.Emit(OpCodes.Ldstr, name ?? $"{pluginClass} {version}"));
            Implement(type, "get_Description", typeof(string), il => il.Emit(OpCodes.Ldstr, ""));
            Implement(type, "get_Author", typeof(string), il => il.Emit(OpCodes.Ldstr, ""));

            type.CreateType();
        }

        assembly.Save(path);
    }

    private static void Implement(TypeBuilder type, string name, Type returnType, Action<ILGenerator> pushResult)
    {
        const MethodAttributes attributes = MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig;
        ILGenerator il = type.DefineMethod(name, attributes, returnType, []).GetILGenerator();
        pushResult(il);
        il.Emit(OpCodes.Ret);
    }
}
