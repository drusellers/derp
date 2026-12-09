using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;

namespace DERP.ModuleManagement;

public sealed record ModuleOperationAddress(string ModuleKey, string OperationId);
public sealed record ModuleOperationSchemas(string ModuleKey, string OperationId, JsonElement Request, JsonElement Result);

/// <summary>Exports registered application contracts only. Shape is not domain validation or permission to execute.</summary>
internal static class ModuleSchemas
{
    private static readonly ConcurrentDictionary<Type, JsonElement> Schemas = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 32,
        TypeInfoResolver = SchemaResolver(),
        Converters = { new JsonStringEnumConverter() }
    };

    private static System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver SchemaResolver()
    {
        var resolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Kind != System.Text.Json.Serialization.Metadata.JsonTypeInfoKind.Object) return;
            // Schema-only metadata must not serialize CLR optional-default sentinels (default structs,
            // Undefined JsonElement, default ImmutableArray). They are not JSON defaults.
            // No object is ever instantiated or deserialized with these private options.
            var constructor = info.Type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
            var parameters = constructor?.GetParameters() ?? [];
            foreach (var property in info.Properties)
            {
                var parameter = parameters.FirstOrDefault(p => string.Equals(p.Name, property.Name, StringComparison.OrdinalIgnoreCase));
                if (parameter is { HasDefaultValue: false } && property.Set is not null) property.IsRequired = true;
            }
            info.CreateObject = () => throw new InvalidOperationException("Schema inspection cannot instantiate application contracts.");
        });
        return resolver;
    }

    internal static JsonElement Request(DERP.Abstractions.Modules.ModuleOperationDefinition operation)
    {
        if (operation.ServiceMethod is null || operation.Parameters.Count == 1) return Export(operation.RequestType);
        var properties = new System.Text.Json.Nodes.JsonObject();
        var required = new System.Text.Json.Nodes.JsonArray();
        foreach (var parameter in operation.Parameters)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(Export(parameter.Type).GetRawText());
            Rebase(node, "#/properties/" + parameter.Name.Replace("~", "~0").Replace("/", "~1"));
            properties[parameter.Name] = node;
            if (parameter.Required) required.Add(parameter.Name);
        }
        var schema = new System.Text.Json.Nodes.JsonObject
        {
            ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false,
            ["required"] = required
        };
        var result = JsonSerializer.SerializeToElement(schema);
        if (result.GetRawText().Length > 65536) throw new InvalidOperationException("Registered module contract exceeds the schema bound.");
        return result;
    }

    private static void Rebase(System.Text.Json.Nodes.JsonNode? node, string root)
    {
        if (node is System.Text.Json.Nodes.JsonObject obj)
        {
            if (obj["$ref"] is System.Text.Json.Nodes.JsonValue reference && reference.TryGetValue<string>(out var value)
                && value.StartsWith('#')) obj["$ref"] = root + value[1..];
            foreach (var child in obj.ToArray()) Rebase(child.Value, root);
        }
        else if (node is System.Text.Json.Nodes.JsonArray array)
            foreach (var child in array) Rebase(child, root);
    }

    internal static JsonElement Export(Type type) => Schemas.GetOrAdd(type, static contract =>
    {
        var text = contract == typeof(void) ? "{\"type\":\"null\"}" : Json.GetJsonSchemaAsNode(contract).ToJsonString();
        if (text.Length > 65536) throw new InvalidOperationException("Registered module contract exceeds the schema bound.");
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 32 });
        return document.RootElement.Clone();
    });
}
