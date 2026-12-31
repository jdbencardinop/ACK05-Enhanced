namespace Ack05Enhanced.Core;

/// <summary>
/// Immutable editing helpers shared by every editor front end. Each method returns a new
/// object and preserves unknown JSON extension data.
/// </summary>
public static class Ack05ConfigurationEditing
{
    /// <summary>
    /// Controls in editor order: the ten keys followed by the three roller controls.
    /// </summary>
    public static IReadOnlyList<Ack05Control> BindingControls { get; } =
    [
        Ack05Control.K1,
        Ack05Control.K2,
        Ack05Control.K3,
        Ack05Control.K4,
        Ack05Control.K5,
        Ack05Control.K6,
        Ack05Control.K7,
        Ack05Control.K8,
        Ack05Control.K9,
        Ack05Control.K10,
        Ack05Control.RollerClockwise,
        Ack05Control.RollerCounterClockwise,
        Ack05Control.RollerPress,
    ];

    public static Ack05Configuration Normalize(Ack05Configuration configuration)
    {
        return new()
        {
            SchemaVersion = Ack05Configuration.CurrentSchemaVersion,
            DefaultProfileId = configuration.DefaultProfileId,
            LayerSwitch = null,
            Profiles = configuration.Profiles
                .Select(NormalizeProfile)
                .ToArray(),
            ExtensionData = configuration.ExtensionData,
        };
    }

    public static Ack05Profile NormalizeProfile(Ack05Profile profile)
    {
        var layerCount = profile.Layers.Length is >= Ack05Configuration.MinimumLayerCount and
            <= Ack05Configuration.MaximumLayerCount
            ? profile.Layers.Length
            : Ack05Configuration.DefaultLayerCount;
        return new()
        {
            Id = profile.Id,
            Name = profile.Name,
            ApplicationMatch = profile.ApplicationMatch,
            TapHolds = profile.TapHolds,
            ComboDefaults = profile.ComboDefaults,
            Combos = profile.Combos,
            RadialMenus = profile.RadialMenus,
            Layers = Enumerable.Range(0, layerCount)
                .Select(index => NormalizeLayer(
                    profile.Layers.SingleOrDefault(layer => layer.Index == index),
                    index))
                .ToArray(),
            ExtensionData = profile.ExtensionData,
        };
    }

    public static Ack05Layer NormalizeLayer(
        Ack05Layer? layer,
        int index)
    {
        var existing = layer?.Bindings.ToDictionary(binding => binding.Control)
            ?? new Dictionary<Ack05Control, Ack05Binding>();
        return new Ack05Layer
        {
            Index = index,
            Bindings = BindingControls
                .Select(control => existing.GetValueOrDefault(control) ?? new Ack05Binding
                {
                    Control = control,
                    Action = DefaultActionForLayer(index),
                })
                .ToArray(),
            ExtensionData = layer?.ExtensionData,
        };
    }

    public static Ack05Layer[] DefaultLayers() =>
        Ack05Configuration.CreateDefault().Profiles[0].Layers;

    public static Ack05Action DefaultActionForLayer(int layerIndex) =>
        layerIndex == 0 ? Ack05Action.Disabled() : Ack05Action.Transparent();

    /// <summary>
    /// Returns the action stored for a control, or the layer default when it is absent.
    /// </summary>
    public static Ack05Binding? FindBinding(Ack05Profile profile, int layerIndex, Ack05Control control) =>
        profile.Layers
            .SingleOrDefault(layer => layer.Index == layerIndex)?
            .Bindings
            .SingleOrDefault(binding => binding.Control == control);

    public static Ack05Action BindingAction(Ack05Profile profile, int layerIndex, Ack05Control control,
        Ack05Scope scope = Ack05Scope.Shared) =>
        FindBinding(profile, layerIndex, control)?.ActionFor(scope) ?? DefaultActionForLayer(layerIndex);

    private static Ack05ApplicationMatch? UpdateMatch(Ack05ApplicationMatch? match, string? name, Ack05Scope scope)
    {
        var shared = scope == Ack05Scope.Shared ? name : match?.ProcessName;
        var overrides = scope == Ack05Scope.Shared ? match?.Overrides
            : Ack05Overrides<string>.Set(match?.Overrides, scope, name);
        return shared is null && overrides is null && match?.ExtensionData is null ? null
            : new Ack05ApplicationMatch
            {
                ProcessName = shared,
                Overrides = overrides,
                ExtensionData = match?.ExtensionData,
            };
    }

    public static Ack05Profile CloneProfile(
        Ack05Profile profile,
        string id,
        string name,
        string? processName,
        Ack05Scope scope = Ack05Scope.Shared) =>
        new()
        {
            Id = id,
            Name = name,
            ApplicationMatch = UpdateMatch(profile.ApplicationMatch, processName, scope),
            Layers = profile.Layers,
            TapHolds = profile.TapHolds,
            ComboDefaults = profile.ComboDefaults,
            Combos = profile.Combos,
            RadialMenus = profile.RadialMenus,
            ExtensionData = profile.ExtensionData,
        };

    public static Ack05Profile CloneProfileWithLayers(
        Ack05Profile profile,
        Ack05Layer[] layers) =>
        new()
        {
            Id = profile.Id,
            Name = profile.Name,
            ApplicationMatch = profile.ApplicationMatch,
            Layers = layers,
            TapHolds = profile.TapHolds,
            ComboDefaults = profile.ComboDefaults,
            Combos = profile.Combos,
            RadialMenus = profile.RadialMenus,
            ExtensionData = profile.ExtensionData,
        };

    public static Ack05Profile CloneProfileWithTapHolds(
        Ack05Profile profile,
        Ack05TapHoldDefinition[] tapHolds) =>
        new()
        {
            Id = profile.Id,
            Name = profile.Name,
            ApplicationMatch = profile.ApplicationMatch,
            Layers = profile.Layers,
            TapHolds = tapHolds,
            ComboDefaults = profile.ComboDefaults,
            Combos = profile.Combos,
            RadialMenus = profile.RadialMenus,
            ExtensionData = profile.ExtensionData,
        };

    public static bool IsRadialControl(Ack05Profile profile, Ack05Control control) =>
        profile.RadialMenus.Any(menu => menu.ActivationControl == control ||
            menu.ForwardControl == control || menu.BackwardControl == control);

    public static Ack05Control[]? FindFreeComboPair(Ack05Profile profile, int layer)
    {
        var keys = BindingControls.Where(c =>
            c is not (Ack05Control.RollerClockwise or Ack05Control.RollerCounterClockwise) &&
            !IsRadialControl(profile, c)).ToArray();
        var used = profile.Combos.Where(c => c.Layers.Contains(layer)).Select(c => c.Controls).ToArray();
        for (var i = 0; i < keys.Length; i++)
        {
            for (var j = i + 1; j < keys.Length; j++)
            {
                if (!used.Any(pair => pair.Contains(keys[i]) && pair.Contains(keys[j])))
                    return [keys[i], keys[j]];
            }
        }
        return null;
    }

    public static Ack05Profile CloneProfileWithCombos(
        Ack05Profile profile,
        Ack05ComboDefaults defaults,
        Ack05ComboDefinition[] combos) =>
        new()
        {
            Id = profile.Id,
            Name = profile.Name,
            ApplicationMatch = profile.ApplicationMatch,
            Layers = profile.Layers,
            TapHolds = profile.TapHolds,
            ComboDefaults = defaults,
            Combos = combos,
            RadialMenus = profile.RadialMenus,
            ExtensionData = profile.ExtensionData,
        };

    public static Ack05Control[] AvailableRadialActivations(Ack05Profile profile, string? editingMenuId = null)
    {
        var reserved = profile.Combos.SelectMany(c => c.Controls).ToHashSet();
        reserved.UnionWith(profile.RadialMenus
            .Where(menu => !string.Equals(menu.Id, editingMenuId, StringComparison.OrdinalIgnoreCase))
            .Select(menu => menu.ActivationControl));
        reserved.UnionWith(profile.Layers.SelectMany(layer => layer.Bindings)
            .Where(binding => binding.AnyAction(action => action.Kind == Ack05ActionKind.TapHold))
            .Select(binding => binding.Control));
        return BindingControls.Where(control =>
            control is not (Ack05Control.RollerClockwise or Ack05Control.RollerCounterClockwise) &&
            !reserved.Contains(control)).ToArray();
    }

    public static Ack05Profile CloneProfileWithRadialMenus(
        Ack05Profile profile,
        Ack05RadialMenuDefinition[] radialMenus) =>
        new()
        {
            Id = profile.Id,
            Name = profile.Name,
            ApplicationMatch = profile.ApplicationMatch,
            Layers = profile.Layers,
            TapHolds = profile.TapHolds,
            ComboDefaults = profile.ComboDefaults,
            Combos = profile.Combos,
            RadialMenus = radialMenus,
            ExtensionData = profile.ExtensionData,
        };

    public static Ack05Profile ReplaceBinding(
        Ack05Profile profile,
        int layerIndex,
        Ack05Control control,
        Ack05Action? action,
        Ack05Scope scope = Ack05Scope.Shared) =>
        CloneProfileWithLayers(profile, profile.Layers
            .Select(layer => layer.Index == layerIndex ? ReplaceBinding(layer, control, action, scope) : layer)
            .ToArray());

    public static Ack05Layer ReplaceBinding(Ack05Layer layer, Ack05Control control, Ack05Action? action,
        Ack05Scope scope = Ack05Scope.Shared) =>
        new()
        {
            Index = layer.Index,
            Bindings = layer.Bindings
                .Select(binding => binding.Control != control || IsRepeatTapHold(binding, action, scope) ? binding
                    : scope == Ack05Scope.Shared
                        ? binding with { Action = action ?? throw new ArgumentNullException(nameof(action)) }
                        : binding with { Overrides = Ack05Overrides<Ack05Action>.Set(binding.Overrides, scope, action) })
                .ToArray(),
            ExtensionData = layer.ExtensionData,
        };

    private static bool IsRepeatTapHold(Ack05Binding binding, Ack05Action? action, Ack05Scope scope)
    {
        // Both editors assign a bare reference. Don't discard explicit metadata edits or mask invalid payloads.
        if (action is not
            {
                Kind: Ack05ActionKind.TapHold, TapHoldId: { } id, ExtensionData: null,
                Keys: null, WheelSteps: null, Target: null, TargetLayer: null, TapHoldThresholdMs: null,
            })
        {
            return false;
        }

        // An inherited match can still be pinned as an explicit platform override.
        var stored = scope == Ack05Scope.Shared ? binding.Action : binding.Overrides?.Get(scope);
        return stored is { Kind: Ack05ActionKind.TapHold } &&
            string.Equals(stored.TapHoldId, id, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Renames or rematches a profile, keeping the default profile pointer on it.
    /// </summary>
    public static Ack05Configuration UpdateProfileFields(
        Ack05Configuration configuration,
        Ack05Profile profile,
        string id,
        string name,
        string? processName,
        Ack05Scope scope = Ack05Scope.Shared)
    {
        var updated = CloneProfile(
            profile,
            id.Trim(),
            name.Trim(),
            string.IsNullOrWhiteSpace(processName) ? null : processName.Trim(), scope);
        var replaced = ReplaceProfile(configuration, profile, updated);
        return WithDefaultProfile(
            replaced,
            string.Equals(configuration.DefaultProfileId, profile.Id, StringComparison.OrdinalIgnoreCase)
                ? updated.Id
                : configuration.DefaultProfileId);
    }

    public static string UniqueProfileId(Ack05Configuration configuration, string prefix = "profile")
    {
        var ids = configuration.Profiles
            .Select(profile => profile.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var index = 1;
        while (ids.Contains($"{prefix}-{index}"))
        {
            index++;
        }

        return $"{prefix}-{index}";
    }

    public static Ack05Configuration AddProfile(Ack05Configuration configuration, out string profileId)
    {
        profileId = UniqueProfileId(configuration);
        var profile = new Ack05Profile
        {
            Id = profileId,
            Name = "New Profile",
            Layers = DefaultLayers(),
        };

        return new Ack05Configuration
        {
            SchemaVersion = configuration.SchemaVersion,
            DefaultProfileId = configuration.DefaultProfileId,
            LayerSwitch = configuration.LayerSwitch,
            Profiles = [.. configuration.Profiles, profile],
            ExtensionData = configuration.ExtensionData,
        };
    }

    /// <summary>
    /// Removes a profile; returns null with an error when it is the last one.
    /// </summary>
    public static Ack05Configuration? RemoveProfile(
        Ack05Configuration configuration,
        Ack05Profile profile,
        out string? error)
    {
        if (configuration.Profiles.Length <= 1)
        {
            error = "Keep at least one profile.";
            return null;
        }

        error = null;
        var profiles = configuration.Profiles.Where(item => !ReferenceEquals(item, profile)).ToArray();
        return new Ack05Configuration
        {
            SchemaVersion = configuration.SchemaVersion,
            DefaultProfileId = string.Equals(
                configuration.DefaultProfileId,
                profile.Id,
                StringComparison.OrdinalIgnoreCase)
                ? profiles[0].Id
                : configuration.DefaultProfileId,
            LayerSwitch = configuration.LayerSwitch,
            Profiles = profiles,
            ExtensionData = configuration.ExtensionData,
        };
    }

    public static Ack05Configuration WithDefaultProfile(Ack05Configuration configuration, string profileId) =>
        new()
        {
            SchemaVersion = configuration.SchemaVersion,
            DefaultProfileId = profileId,
            LayerSwitch = configuration.LayerSwitch,
            Profiles = configuration.Profiles,
            ExtensionData = configuration.ExtensionData,
        };

    /// <summary>
    /// Appends a default layer; returns null with an error at the layer limit.
    /// </summary>
    public static Ack05Profile? AddLayer(Ack05Profile profile, out string? error)
    {
        if (profile.Layers.Length >= Ack05Configuration.MaximumLayerCount)
        {
            error = $"A profile can contain up to {Ack05Configuration.MaximumLayerCount} layers.";
            return null;
        }

        error = null;
        return CloneProfileWithLayers(profile, [.. profile.Layers, NormalizeLayer(null, profile.Layers.Length)]);
    }

    /// <summary>
    /// Removes the highest layer unless the minimum is reached or anything still targets it.
    /// </summary>
    public static Ack05Profile? RemoveLastLayer(Ack05Profile profile, out string? error)
    {
        if (profile.Layers.Length <= Ack05Configuration.MinimumLayerCount)
        {
            error = $"Keep at least {Ack05Configuration.MinimumLayerCount} layers.";
            return null;
        }

        var index = profile.Layers.Length - 1;
        error = FindLayerReference(profile, index);
        return error is null
            ? CloneProfileWithLayers(profile, profile.Layers.Where(layer => layer.Index != index).ToArray())
            : null;
    }

    private static string? FindLayerReference(Ack05Profile profile, int index)
    {
        var binding = profile.Layers
            .SelectMany(layer => layer.Bindings.Select(binding => (layer.Index, binding)))
            .FirstOrDefault(item => item.binding.AnyAction(action => action.TargetLayer == index));
        if (binding.binding is not null)
        {
            return $"Layer {index} is still referenced by Layer {binding.Index} {binding.binding.Control}; remove that layer action first.";
        }

        if (profile.TapHolds.FirstOrDefault(definition =>
                definition.OnTap.TargetLayer == index || definition.OnHold.TargetLayer == index) is { } tapHold)
        {
            return $"Layer {index} is still referenced by Tap & Hold {tapHold.Id}; change that slot first.";
        }

        if (profile.Combos.FirstOrDefault(definition =>
                definition.Layers.Contains(index) || definition.Action.TargetLayer == index) is { } combo)
        {
            return $"Layer {index} is still referenced by Combo {combo.Id}; change its scope or output first.";
        }

        if (profile.RadialMenus.FirstOrDefault(definition =>
                definition.Segments.Any(segment => segment.Action.TargetLayer == index)) is { } radial)
        {
            return $"Layer {index} is still referenced by Radial Menu {radial.Id}; change that segment first.";
        }

        return null;
    }

    /// <summary>
    /// Replaces <paramref name="previous"/> (matched by reference) and returns a new configuration.
    /// </summary>
    public static Ack05Configuration ReplaceProfile(
        Ack05Configuration configuration,
        Ack05Profile previous,
        Ack05Profile updated) =>
        new()
        {
            SchemaVersion = configuration.SchemaVersion,
            DefaultProfileId = configuration.DefaultProfileId,
            LayerSwitch = configuration.LayerSwitch,
            Profiles = configuration.Profiles
                .Select(profile => ReferenceEquals(profile, previous) ? updated : profile)
                .ToArray(),
            ExtensionData = configuration.ExtensionData,
        };
}
