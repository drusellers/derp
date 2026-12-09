using System.Reflection;

namespace DERP.Abstractions.Modules;

/// <summary>Describes an explicitly named application method. Never discovers handlers or invokes anything.</summary>
public static class ModuleOperation
{
    public static ModuleOperationDefinition ForMethod<TService>(string id, string name, string description,
        ModuleOperationKind kind, string methodName, Type[] parameterTypes, string[]? permissions = null)
    {
        return ForMethod(typeof(TService), id, name, description, kind, methodName, parameterTypes, permissions);
    }

    public static ModuleOperationDefinition ForMethod(Type serviceType, string id, string name, string description,
        ModuleOperationKind kind, string methodName, Type[] parameterTypes, string[]? permissions = null)
    {
        var method = serviceType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static,
            null, parameterTypes, null) ?? throw new InvalidOperationException($"Declared module operation {id} has no matching method.");
        var parameters = method.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)).ToArray();
        var result = method.ReturnType;
        if (result.IsGenericType && (result.GetGenericTypeDefinition() == typeof(Task<>) || result.GetGenericTypeDefinition() == typeof(ValueTask<>)))
            result = result.GenericTypeArguments[0];
        else if (result == typeof(Task) || result == typeof(ValueTask)) result = typeof(void);
        return new(id, name, description, kind, parameters.Length == 1 ? parameters[0].ParameterType : typeof(object),
            result, Array.AsReadOnly(permissions ?? []))
        {
            ServiceMethod = serviceType.FullName + "." + method.Name,
            Parameters = Array.AsReadOnly(parameters.Select(p => new ModuleParameterDefinition(p.Name!, p.ParameterType, !p.HasDefaultValue)).ToArray())
        };
    }
}
