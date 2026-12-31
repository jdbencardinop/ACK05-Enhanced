using System.Text.Json.Serialization;

namespace Ack05Enhanced.Core;

public enum Ack05Scope { Shared, Windows, MacOS }

public static class Ack05Platform
{
    public static Ack05Scope Host => OperatingSystem.IsMacOS() ? Ack05Scope.MacOS
        : OperatingSystem.IsWindows() ? Ack05Scope.Windows : Ack05Scope.Shared;

    public static string Label(this Ack05Scope scope) =>
        scope == Ack05Scope.MacOS ? "macOS" : scope.ToString();

    public static bool IsPortable(this Ack05ActionKind kind) =>
        kind is Ack05ActionKind.Copy or Ack05ActionKind.Paste or Ack05ActionKind.Cut or Ack05ActionKind.Undo;

    public static Ack05Action Resolve(this Ack05Binding binding, Ack05Scope host)
    {
        var action = binding.ActionFor(host);
        if (!action.Kind.IsPortable())
        {
            return action;
        }

        var modifier = host == Ack05Scope.MacOS ? Ack05KeyboardKey.LeftWindows : Ack05KeyboardKey.LeftControl;
        return Ack05Action.KeyboardChord(modifier, action.Kind switch
        {
            Ack05ActionKind.Copy => Ack05KeyboardKey.C,
            Ack05ActionKind.Paste => Ack05KeyboardKey.V,
            Ack05ActionKind.Cut => Ack05KeyboardKey.X,
            Ack05ActionKind.Undo => Ack05KeyboardKey.Z,
            _ => throw new ArgumentOutOfRangeException(nameof(binding)),
        });
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Ack05Overrides<T> where T : class
{
    public T? Windows { get; init; }

    [JsonPropertyName("macos")]
    public T? MacOS { get; init; }

    public T? Get(Ack05Scope scope) => scope switch
    {
        Ack05Scope.Shared => null,
        Ack05Scope.Windows => Windows,
        Ack05Scope.MacOS => MacOS,
        _ => throw new ArgumentOutOfRangeException(nameof(scope)),
    };

    public static Ack05Overrides<T>? Set(Ack05Overrides<T>? original, Ack05Scope scope, T? value)
    {
        var updated = original ?? new Ack05Overrides<T>();
        updated = scope switch
        {
            Ack05Scope.Windows => updated with { Windows = value },
            Ack05Scope.MacOS => updated with { MacOS = value },
            _ => throw new ArgumentOutOfRangeException(nameof(scope)),
        };
        return updated is { Windows: null, MacOS: null } ? null : updated;
    }
}
