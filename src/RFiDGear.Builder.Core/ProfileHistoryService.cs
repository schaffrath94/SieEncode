using System.Text.Json;
using System.Text.RegularExpressions;

namespace RFiDGear.Builder.Core;

public sealed record ProfileHistoryEntry(
    string ProfileId,
    string Version,
    DateTimeOffset? ModifiedAt,
    string Digest,
    string Path,
    bool IsCurrent,
    bool IntegrityValid,
    string Issue)
{
    public string Kind { get; init; } = "";
    internal string CurrentDigest { get; init; } = "";
    internal FileRevision CurrentRevision { get; init; } = FileRevision.Missing;
}

public sealed record ProfileRestoreResult(string ProfilePath, string RestoredFromPath, string Version, string PreviousVersion);

public sealed class ProfileHistoryService
{
    private readonly ProfileStore store;

    public ProfileHistoryService(ProfileStore store) => this.store = store ?? throw new ArgumentNullException(nameof(store));

    public IReadOnlyList<ProfileHistoryEntry> List(string profileId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        var current = store.Load().Get(profileId);
        var kind = current.Profile.Kind;
        var path = ProfilePath(profileId, kind);
        var revision = ConcurrentFileWriter.Capture(path);
        var digest = ProfileIdentityService.ComputeDigest(current);
        var entries = new List<ProfileHistoryEntry>
        {
            new(profileId, current.Profile.Version, current.Profile.ModifiedAt, digest,
                revision.Exists ? path : "Gebündelter Profilstand", true, true, "")
        };
        entries.AddRange(store.ListHistory(profileId).Select(file => InspectSnapshot(profileId, kind, file)));
        return entries.Select(entry => entry with { Kind = kind, CurrentDigest = digest, CurrentRevision = revision })
            .OrderByDescending(entry => entry.IsCurrent)
            .ThenByDescending(entry => entry.ModifiedAt)
            .ThenByDescending(entry => entry.Version, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public ProfileDefinition Load(ProfileHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.IntegrityValid) throw new InvalidDataException("Historienstand ist beschädigt und kann nicht verwendet werden: " + entry.Issue);
        var profile = entry.IsCurrent ? new ProfileEditingService().Clone(CurrentFor(entry))
            : LoadAndValidateSnapshot(entry.ProfileId, entry.Kind, entry.Path);
        if (profile.Profile.Version != entry.Version || ProfileIdentityService.ComputeDigest(profile) != entry.Digest)
            throw new InvalidDataException("Der gewählte Historienstand wurde verändert. Bitte die Historie erneut öffnen.");
        return profile;
    }

    public ProfileDiffReport CompareWithCurrent(ProfileHistoryEntry entry, DateTime? now = null)
    {
        var historical = Load(entry);
        var current = CurrentFor(entry);
        return new ProfileDiffService().Compare(
            new ComposedProfiles([historical], historical.Applications, historical.Variables),
            new ComposedProfiles([current], current.Applications, current.Variables),
            $"Historie {historical.Profile.Version}", $"Aktuell {current.Profile.Version}", now);
    }

    public ProfileRestoreResult RestoreAsNewVersion(ProfileHistoryEntry entry, string newVersion)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsCurrent) throw new InvalidDataException("Der aktuelle Profilstand muss nicht wiederhergestellt werden.");
        newVersion = (newVersion ?? "").Trim();
        if (!Regex.IsMatch(newVersion, "^[A-Za-z0-9][A-Za-z0-9._+-]*$", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Neue Profilversion darf nur Buchstaben, Ziffern sowie . _ + - enthalten.");

        var versions = List(entry.ProfileId).Select(item => item.Version).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (versions.Contains(newVersion))
            throw new InvalidDataException($"Profilversion '{newVersion}' ist bereits aktuell oder in der Historie vorhanden. Bitte eine neue eindeutige Version vergeben.");

        var current = CurrentFor(entry);
        var restored = Load(entry);
        restored.Profile.Version = newVersion;
        var path = entry.Kind == "base"
            ? store.SaveBase(restored, entry.CurrentRevision)
            : store.SaveCustomer(restored, entry.CurrentRevision);
        return new ProfileRestoreResult(path, entry.Path, newVersion, current.Profile.Version);
    }

    private ProfileDefinition CurrentFor(ProfileHistoryEntry entry)
    {
        var current = store.Load().Get(entry.ProfileId);
        var path = ProfilePath(entry.ProfileId, current.Profile.Kind);
        if (entry.Kind != current.Profile.Kind || ProfileIdentityService.ComputeDigest(current) != entry.CurrentDigest ||
            ConcurrentFileWriter.Capture(path) != entry.CurrentRevision)
            throw new ConcurrentFileChangeException(path);
        return current;
    }

    private ProfileHistoryEntry InspectSnapshot(string profileId, string kind, string path)
    {
        try
        {
            var profile = LoadAndValidateSnapshot(profileId, kind, path);
            return new(profileId, profile.Profile.Version, profile.Profile.ModifiedAt,
                ProfileIdentityService.ComputeDigest(profile), Path.GetFullPath(path), false, true, "");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return new(profileId, "?", null, "", Path.GetFullPath(path), false, false, exception.Message);
        }
    }

    private ProfileDefinition LoadAndValidateSnapshot(string profileId, string kind, string path)
    {
        var fullPath = Path.GetFullPath(path);
        var expectedDirectory = Path.GetFullPath(store.GetHistoryDirectory(profileId));
        if (!string.Equals(Path.GetDirectoryName(fullPath), expectedDirectory, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetExtension(fullPath), ".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Historienpfad liegt nicht im geschützten Profil-Historienordner.");
        if (!File.Exists(fullPath)) throw new FileNotFoundException("Historienstand wurde nicht gefunden.", fullPath);

        using var stream = File.OpenRead(fullPath);
        var profile = JsonSerializer.Deserialize<ProfileDefinition>(stream, ProfileEditingService.SerializationOptions)
            ?? throw new InvalidDataException("Historienstand ist leer.");
        if (kind is not ("base" or "customer") || profile.Profile.Id != profileId || profile.Profile.Kind != kind)
            throw new InvalidDataException("Historienstand gehört nicht zum gewählten Profil oder Profiltyp.");
        var issues = ProfileValidator.Validate(profile);
        if (issues.Count > 0) throw new InvalidDataException("Historienstand ist fachlich ungültig: " + string.Join("; ", issues.Select(issue => issue.Message)));

        var match = Regex.Match(Path.GetFileName(fullPath), "_([0-9A-Fa-f]{12})\\.json$");
        if (!match.Success || !ProfileIdentityService.ComputeDigest(profile).StartsWith(match.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Historienstand besteht die SHA-256-Integritätsprüfung nicht.");
        return profile;
    }

    private string ProfilePath(string profileId, string kind) => kind switch
    {
        "base" => store.GetBasePath(profileId),
        "customer" => store.GetCustomerPath(profileId),
        _ => throw new InvalidDataException("Unbekannter Profiltyp.")
    };
}
