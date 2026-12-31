namespace Ack05Enhanced.Core;

public enum Ack05EditResult
{
    Applied,
    Unchanged,
    Invalid,
}

/// <summary>
/// UI-agnostic editor document: the working configuration, its saved baseline, undo/redo
/// history, file identity, and recovery-draft snapshots. Front ends own selection and dialogs.
/// </summary>
public sealed class Ack05EditorDocument
{
    private readonly Stack<Ack05Configuration> _undoHistory = new();
    private readonly Stack<Ack05Configuration> _redoHistory = new();
    private string _currentJson;
    private string _savedBaselineJson;

    public Ack05EditorDocument(
        Ack05Configuration configuration,
        string? path = null,
        string? loadedFileFingerprint = null,
        string? savedBaselineJson = null)
    {
        Configuration = Ack05ConfigurationEditing.Normalize(configuration);
        Path = path is null ? null : System.IO.Path.GetFullPath(path);
        LoadedFileFingerprint = loadedFileFingerprint;
        _currentJson = Ack05ConfigurationJson.Serialize(Configuration);
        _savedBaselineJson = savedBaselineJson ?? _currentJson;
    }

    public event EventHandler? Changed;

    public Ack05Configuration Configuration { get; private set; }

    public string? Path { get; private set; }

    public string? LoadedFileFingerprint { get; private set; }

    public bool IsDirty => !string.Equals(_currentJson, _savedBaselineJson, StringComparison.Ordinal);

    public bool CanUndo => _undoHistory.Count > 0;

    public bool CanRedo => _redoHistory.Count > 0;

    public string DisplayName => Path is null ? "Untitled" : System.IO.Path.GetFileName(Path);

    /// <summary>
    /// True when the file on disk no longer matches the version this document loaded or saved.
    /// </summary>
    public bool HasChangedOnDisk =>
        Path is not null &&
        File.Exists(Path) &&
        !string.Equals(LoadedFileFingerprint, Ack05RecoveryDraftStore.Fingerprint(Path), StringComparison.Ordinal);

    public static Ack05EditorDocument CreateDefault() => new(Ack05Configuration.CreateDefault());

    public static Ack05EditorDocument Open(string path) =>
        new(Ack05ConfigFileStore.Load(path), path, Ack05RecoveryDraftStore.Fingerprint(path));

    public static Ack05EditorDocument FromRecoveryDraft(Ack05RecoveryDraft draft)
    {
        var baseline = Ack05ConfigurationEditing.Normalize(
            Ack05ConfigurationJson.Deserialize(draft.SavedBaselineJson));
        return new(
            Ack05ConfigurationJson.Deserialize(draft.DraftJson),
            draft.SourcePath,
            draft.SavedFileFingerprint,
            Ack05ConfigurationJson.Serialize(baseline));
    }

    public IReadOnlyList<string> Validate() => Ack05ConfigurationValidator.Validate(Configuration);

    public Ack05Profile? FindProfile(string? profileId) =>
        Configuration.Profiles.FirstOrDefault(profile =>
            string.Equals(profile.Id, profileId, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Records an undo step and replaces the configuration. With <paramref name="requireValid"/>,
    /// an invalid result is rejected and the first validation error is returned.
    /// </summary>
    public Ack05EditResult Apply(Ack05Configuration updated, out string? error, bool requireValid = true)
    {
        error = null;
        if (requireValid)
        {
            var errors = Ack05ConfigurationValidator.Validate(updated);
            if (errors.Count > 0)
            {
                error = errors[0];
                return Ack05EditResult.Invalid;
            }
        }

        var json = Ack05ConfigurationJson.Serialize(updated);
        if (string.Equals(json, _currentJson, StringComparison.Ordinal))
        {
            return Ack05EditResult.Unchanged;
        }

        _undoHistory.Push(Configuration);
        _redoHistory.Clear();
        SetConfiguration(updated, json);
        return Ack05EditResult.Applied;
    }

    public Ack05EditResult AssignTapHold(
        string profileId,
        int layerIndex,
        Ack05Control control,
        string definitionId,
        out string? error,
        Ack05Scope scope = Ack05Scope.Shared)
    {
        if (FindProfile(profileId) is { } profile)
        {
            var binding = Ack05ConfigurationEditing.FindBinding(profile, layerIndex, control);
            // Only an explicit reference is a no-op. An inherited match can still be pinned.
            var stored = scope == Ack05Scope.Shared ? binding?.Action : binding?.Overrides?.Get(scope);
            if (stored is { Kind: Ack05ActionKind.TapHold, TapHoldId: { } id } &&
                string.Equals(id, definitionId, StringComparison.OrdinalIgnoreCase))
            {
                error = null;
                return Ack05EditResult.Unchanged;
            }
        }

        return SetBinding(profileId, layerIndex, control, Ack05Action.TapHold(definitionId), out error, scope);
    }

    public Ack05EditResult SetBinding(
        string profileId,
        int layerIndex,
        Ack05Control control,
        Ack05Action? action,
        out string? error,
        Ack05Scope scope = Ack05Scope.Shared)
    {
        if (FindProfile(profileId) is not { } profile)
        {
            error = $"Profile '{profileId}' no longer exists.";
            return Ack05EditResult.Invalid;
        }

        if (scope == Ack05Scope.Shared && action is null)
        {
            error = "Only platform overrides can be cleared.";
            return Ack05EditResult.Invalid;
        }

        var updated = Ack05ConfigurationEditing.ReplaceBinding(profile, layerIndex, control, action, scope);
        return Apply(Ack05ConfigurationEditing.ReplaceProfile(Configuration, profile, updated), out error);
    }

    public bool Undo()
    {
        if (_undoHistory.Count == 0)
        {
            return false;
        }

        _redoHistory.Push(Configuration);
        SetConfiguration(_undoHistory.Pop());
        return true;
    }

    public bool Redo()
    {
        if (_redoHistory.Count == 0)
        {
            return false;
        }

        _undoHistory.Push(Configuration);
        SetConfiguration(_redoHistory.Pop());
        return true;
    }

    /// <summary>
    /// Restores the saved version as an undoable step. Returns false when nothing changed.
    /// </summary>
    public bool RevertToSaved()
    {
        if (!IsDirty)
        {
            return false;
        }

        _undoHistory.Push(Configuration);
        _redoHistory.Clear();
        SetConfiguration(Ack05ConfigurationEditing.Normalize(
            Ack05ConfigurationJson.Deserialize(_savedBaselineJson)));
        return true;
    }

    /// <summary>
    /// Validates and atomically writes the configuration, then makes it the saved baseline.
    /// </summary>
    public void Save(string? path = null)
    {
        var target = path ?? Path ?? throw new InvalidOperationException(
            "Choose a configuration path before saving.");
        Ack05ConfigurationValidator.ValidateOrThrow(Configuration);
        var fullPath = System.IO.Path.GetFullPath(target);
        Ack05ConfigFileStore.SaveAtomic(fullPath, Configuration);
        Path = fullPath;
        LoadedFileFingerprint = Ack05RecoveryDraftStore.Fingerprint(fullPath);
        _savedBaselineJson = _currentJson;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Ack05RecoveryDraft CreateRecoveryDraft() =>
        new(_currentJson, _savedBaselineJson, Path, LoadedFileFingerprint, DateTimeOffset.UtcNow);

    private void SetConfiguration(Ack05Configuration configuration, string? json = null)
    {
        Configuration = configuration;
        _currentJson = json ?? Ack05ConfigurationJson.Serialize(configuration);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
