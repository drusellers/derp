using System.Collections.Frozen;

namespace DERP.UserInterfaceManagement;

public sealed record UiFieldDefinition(string Key, string OwnerKind, string OwnerKey, string Name, string Description,
    string ValueKind, bool Input, bool Required, IReadOnlyList<string> Permissions, string? Presence = null)
{
    public bool RequiresResourceContext { get; init; }
}
public enum UiActionKind { Navigation, Dialog, BusinessOperation }
public sealed record UiActionDefinition(string Key, string OwnerKind, string OwnerKey, string Name, string Description,
    UiActionKind Kind, IReadOnlyList<string> Permissions, Type? InputType = null, string? ExistingHandler = null,
    string? Effects = null);

/// <summary>Definitions are independent of rendering. A declared target may be absent in the current view.</summary>
public sealed class UiTargetRegistry
{
    private readonly FrozenDictionary<string, UiFieldDefinition> fields;
    private readonly FrozenDictionary<string, UiActionDefinition> actions;
    public UiTargetRegistry(IEnumerable<UiFieldDefinition> fields, IEnumerable<UiActionDefinition> actions)
    {
        var fs = fields.Select(f => f with { Permissions = Array.AsReadOnly(f.Permissions.ToArray()) }).ToArray();
        var acts = actions.Select(a => a with { Permissions = Array.AsReadOnly(a.Permissions.ToArray()) }).ToArray();
        void Validate(string key, string kind, string owner, string name, string description, IReadOnlyList<string> permissions)
        {
            WidgetRegistry.RequireKey(key); WidgetRegistry.RequireKey(owner);
            if (kind is not ("screen" or "widget") || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(description)
                || permissions.Count == 0 || permissions.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Invalid semantic UI target.");
        }
        foreach (var f in fs)
        {
            Validate(f.Key, f.OwnerKind, f.OwnerKey, f.Name, f.Description, f.Permissions);
            ArgumentException.ThrowIfNullOrWhiteSpace(f.ValueKind);
        }
        foreach (var a in acts)
        {
            Validate(a.Key, a.OwnerKind, a.OwnerKey, a.Name, a.Description, a.Permissions);
            if (!Enum.IsDefined(a.Kind) || a.Kind == UiActionKind.BusinessOperation && (a.InputType is null || string.IsNullOrWhiteSpace(a.ExistingHandler)))
                throw new ArgumentException("Business actions must describe an existing typed operation.");
        }
        if (fs.Select(f => Id(f.OwnerKind, f.OwnerKey, f.Key)).Distinct().Count() != fs.Length
            || acts.Select(a => Id(a.OwnerKind, a.OwnerKey, a.Key)).Distinct().Count() != acts.Length)
            throw new ArgumentException("UI target keys must be unique within their owner and kind.");
        this.fields = fs.ToFrozenDictionary(f => Id(f.OwnerKind, f.OwnerKey, f.Key));
        this.actions = acts.ToFrozenDictionary(a => Id(a.OwnerKind, a.OwnerKey, a.Key));
    }
    public static string Id(string kind, string owner, string key) => kind + ":" + owner + ":" + key;
    public IReadOnlyList<UiFieldDefinition> Fields => fields.Values.OrderBy(f => Id(f.OwnerKind, f.OwnerKey, f.Key), StringComparer.Ordinal).ToArray();
    public IReadOnlyList<UiActionDefinition> Actions => actions.Values.OrderBy(a => Id(a.OwnerKind, a.OwnerKey, a.Key), StringComparer.Ordinal).ToArray();
    public bool Has(string kind, string ownerKind, string owner, string key) => kind switch
    {
        "field" => fields.ContainsKey(Id(ownerKind, owner, key)),
        "action" => actions.ContainsKey(Id(ownerKind, owner, key)),
        _ => false
    };
}
