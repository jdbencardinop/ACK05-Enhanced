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
                .Select(control => new Ack05Binding
                {
                    Control = control,
                    Action = existing.TryGetValue(control, out var binding)
                        ? binding.Action
                        : DefaultActionForLayer(index),
                    ExtensionData = binding?.ExtensionData,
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
    public static Ack05Action BindingAction(Ack05Profile profile, int layerIndex, Ack05Control control) =>
        profile.Layers
            .SingleOrDefault(layer => layer.Index == layerIndex)?
            .Bindings
            .SingleOrDefault(binding => binding.Control == control)
            ?.Action ?? DefaultActionForLayer(layerIndex);

    public static Ack05Profile CloneProfile(
        Ack05Profile profile,
        string id,
        string name,
        string? processName) =>
        new()
        {
            Id = id,
            Name = name,
            ApplicationMatch = processName is null
                ? null
                : new Ack05ApplicationMatch
                {
                    ProcessName = processName,
                    ExtensionData = profile.ApplicationMatch?.ExtensionData,
                },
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
        Ack05Action action) =>
        new()
        {
            Id = profile.Id,
            Name = profile.Name,
            ApplicationMatch = profile.ApplicationMatch,
            Layers = profile.Layers
                .Select(layer => layer.Index == layerIndex ? ReplaceBinding(layer, control, action) : layer)
                .ToArray(),
            TapHolds = profile.TapHolds,
            ComboDefaults = profile.ComboDefaults,
            Combos = profile.Combos,
            RadialMenus = profile.RadialMenus,
            ExtensionData = profile.ExtensionData,
        };

    public static Ack05Layer ReplaceBinding(Ack05Layer layer, Ack05Control control, Ack05Action action) =>
        new()
        {
            Index = layer.Index,
            Bindings = layer.Bindings
                .Select(binding => binding.Control == control
                    ? new Ack05Binding
                    {
                        Control = control,
                        Action = action,
                        ExtensionData = binding.ExtensionData,
                    }
                    : binding)
                .ToArray(),
            ExtensionData = layer.ExtensionData,
        };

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
